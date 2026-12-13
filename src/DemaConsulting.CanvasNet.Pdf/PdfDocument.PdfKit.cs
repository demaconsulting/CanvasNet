using System.Numerics;
using System.Runtime.CompilerServices;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Drawing;
using Kit = DemaConsulting.PdfKit;
using KitObjects = DemaConsulting.PdfKit.Objects;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The trial PdfKit-driven render path: opens the document with <c>DemaConsulting.PdfKit.Core</c>
///     and lets its content interpreter drive this class's existing rasterizer (see
///     <c>PdfDocument.PdfKit.Device.cs</c> for the event adapter). Everything here is internal and
///     off by default.
/// </summary>
public sealed partial class PdfDocument
{
    /// <summary>The backend that parses and interprets a document.</summary>
    internal enum PdfBackend
    {
        /// <summary>This class's own parser and content-stream interpreter (the default).</summary>
        Legacy,

        /// <summary>The trial path: PdfKit parses and interprets, this class rasterizes.</summary>
        PdfKit,
    }

    /// <summary>
    ///     Gets or sets the backend the public <c>Open</c> overloads use. A test hook, never read
    ///     from the environment and never changed by production code: the default is
    ///     <see cref="PdfBackend.Legacy"/>.
    /// </summary>
    internal static PdfBackend DefaultBackend { get; set; } = PdfBackend.Legacy;

    /// <summary>The PdfKit document of a document opened with <see cref="PdfBackend.PdfKit"/>, otherwise <see langword="null"/>.</summary>
    private readonly Kit.PdfDocument? _kit;

    /// <summary>The shared font cache of every PdfKit interpreter run of this document (page, pattern cells, soft-mask groups).</summary>
    private readonly Kit.PdfInterpreterCache _kitCache = new();

    /// <summary>The PdfKit objects already bridged to this class's object model, by reference identity.</summary>
    private readonly Dictionary<object, PdfObject> _kitBridged = new(ReferenceEqualityComparer.Instance);

    /// <summary>The indirect objects already resolved through PdfKit.</summary>
    private readonly Dictionary<KitObjects.PdfObjectId, PdfObject> _kitResolved = [];

    /// <summary>The PdfKit dictionary (or stream) behind each bridged dictionary (or stream), so a bridged value can be handed back to PdfKit.</summary>
    private readonly Dictionary<PdfObject, KitObjects.PdfDictionary> _kitDictionaries = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    ///     The content issues PdfKit reported while rendering (all runs of the last render, cleared at the
    ///     start of every render): the PdfKit path is lenient where the built-in path throws.
    /// </summary>
    internal List<Kit.PdfContentIssue> KitIssues { get; } = [];

    /// <summary>
    ///     Gets the number of inline images the last render skipped: the built-in path never painted inline
    ///     images (<c>BI</c>/<c>ID</c>/<c>EI</c> are ignored), and the trial path keeps that behavior so the two
    ///     are comparable; painting them is a decision for when PdfKit becomes the default.
    /// </summary>
    internal int KitInlineImagesSkipped { get; private set; }

    /// <summary>
    ///     Initializes a new instance backed by an already-opened PdfKit document.
    /// </summary>
    /// <param name="kit">The PdfKit document; owned (disposed) by this instance.</param>
    private PdfDocument(Kit.PdfDocument kit)
    {
        _buffer = [];
        _xref = [];
        _kit = kit;
        _pages = BuildKitPageList(kit);
    }

    /// <summary>Opens a document with PdfKit, mapping its exceptions to this class's contract.</summary>
    /// <param name="bytes">The document bytes.</param>
    /// <param name="password">The password, or <see langword="null"/> for the empty user password.</param>
    private static PdfDocument OpenWithPdfKit(byte[] bytes, string? password)
    {
        Kit.PdfDocument kit;
        try
        {
            kit = Kit.PdfDocument.Open(bytes, password);
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitException(ex, password);
        }

        try
        {
            return new PdfDocument(kit);
        }
        catch
        {
            kit.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Maps a PdfKit exception to this class's documented contract:
    ///     <see cref="InvalidDataException"/> for a malformed document and
    ///     <see cref="UnsupportedImageFeatureException"/> for a password problem or an unsupported feature.
    /// </summary>
    /// <param name="exception">The PdfKit exception.</param>
    /// <param name="password">The password the document was opened with, if any.</param>
    private static Exception MapKitException(Kit.PdfException exception, string? password = null) => exception switch
    {
        Kit.PdfPasswordException => new UnsupportedImageFeatureException(
            password is null ? "pdf-encrypted-password-required" : "pdf-encrypted-incorrect-password",
            exception.Message),
        Kit.PdfUnsupportedFeatureException => new UnsupportedImageFeatureException("pdf-unsupported", exception.Message),
        _ => new InvalidDataException(exception.Message, exception),
    };

    /// <summary>
    ///     Builds the page list of a PdfKit document: the displayed size comes from the raw
    ///     <c>/MediaBox</c> (not the crop box), as for the built-in path.
    /// </summary>
    /// <param name="kit">The PdfKit document.</param>
    /// <returns>The pages, in document order; <see cref="_pageDetails"/> is filled in lock-step.</returns>
    private List<PdfPageInfo> BuildKitPageList(Kit.PdfDocument kit)
    {
        var pages = new List<PdfPageInfo>();
        try
        {
            foreach (var page in kit.Pages)
            {
                var box = page.MediaBox;
                var x0 = Math.Min(box.Left, box.Right);
                var y0 = Math.Min(box.Bottom, box.Top);
                var width = Math.Abs(box.Right - box.Left);
                var height = Math.Abs(box.Top - box.Bottom);
                var rotation = ((page.Rotation % 360) + 360) % 360;
                var (displayWidth, displayHeight) = rotation is 90 or 270 ? (height, width) : (width, height);
                pages.Add(new PdfPageInfo((int)Math.Round(displayWidth), (int)Math.Round(displayHeight), rotation));
                _pageDetails.Add((PdfObject.NullValue, x0, y0, width, height, null));
            }
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitException(ex);
        }

        return pages;
    }

    /// <summary>
    ///     Converts a PdfKit object into this class's object model. References stay references (they resolve
    ///     lazily through <see cref="ResolveKitReference"/>); a bridged value is created once per PdfKit
    ///     instance so the identity-keyed caches of the rasterizer keep working.
    /// </summary>
    /// <param name="value">The PdfKit object, or <see langword="null"/> for none.</param>
    /// <returns>The bridged value.</returns>
    private PdfObject ToCn(KitObjects.PdfObject? value)
    {
        switch (value)
        {
            case null or KitObjects.PdfNull:
                return PdfObject.NullValue;
            case KitObjects.PdfBoolean boolean:
                return PdfObject.FromBoolean(boolean.Value);
            case KitObjects.PdfNumber number:
                return PdfObject.FromNumber(number.ToDouble());
            case KitObjects.PdfName name:
                return PdfObject.FromName(name.Value);
            case KitObjects.PdfString text:
                return PdfObject.FromString(text.Bytes.ToArray());
            case KitObjects.PdfReference reference:
                return PdfObject.FromReference(reference.Id.Number, reference.Id.Generation);
        }

        if (_kitBridged.TryGetValue(value, out var cached))
        {
            return cached;
        }

        PdfObject bridged;
        switch (value)
        {
            case KitObjects.PdfArray array:
                bridged = PdfObject.FromArray([.. array.Select(ToCn)]);
                break;
            case KitObjects.PdfStream stream:
                bridged = ToCnStream(stream);
                break;
            case KitObjects.PdfDictionary dictionary:
                bridged = PdfObject.FromDictionary(ToCnEntries(dictionary));
                _kitDictionaries[bridged] = dictionary;
                break;
            default:
                bridged = PdfObject.NullValue;
                break;
        }

        _kitBridged[value] = bridged;
        return bridged;
    }

    /// <summary>Converts the entries of a PdfKit dictionary.</summary>
    private Dictionary<string, PdfObject> ToCnEntries(KitObjects.PdfDictionary dictionary)
    {
        var entries = new Dictionary<string, PdfObject>(dictionary.Count);
        foreach (var (key, entry) in dictionary)
        {
            entries[key.Value] = ToCn(entry);
        }

        return entries;
    }

    /// <summary>
    ///     Converts a PdfKit stream. An image stream is handed over with PdfKit's partially decoded bytes
    ///     (every filter except the image-specific ones removed) and <c>/Filter</c>/<c>/DecodeParms</c>
    ///     rewritten to the remaining ones, so the existing pixel decoders apply unchanged; any other stream
    ///     decodes fully through PdfKit on demand.
    /// </summary>
    private PdfObject ToCnStream(KitObjects.PdfStream stream)
    {
        var entries = ToCnEntries(stream.Dictionary);
        var bridged = PdfObject.FromStream(entries, 0);
        bridged.KitStream = stream;
        _kitDictionaries[bridged] = stream.Dictionary;

        if (stream.Dictionary.TryGetValue("Subtype", out var subtype) && subtype is KitObjects.PdfName { Value: "Image" })
        {
            KitObjects.PdfStreamDecodeResult decoded;
            try
            {
                decoded = stream.Decode(_kit);
            }
            catch (Kit.PdfException ex)
            {
                throw MapKitException(ex);
            }

            bridged.KitData = decoded.Data.ToArray();
            entries.Remove("Filter");
            entries.Remove("DecodeParms");
            if (decoded.RemainingFilters.Count > 0)
            {
                entries["Filter"] = PdfObject.FromArray([.. decoded.RemainingFilters.Select(f => PdfObject.FromName(f.Value))]);
                entries["DecodeParms"] = PdfObject.FromArray([.. decoded.RemainingDecodeParms.Select(ToCn)]);
            }
        }

        return bridged;
    }

    /// <summary>Resolves an indirect reference through PdfKit (the PdfKit counterpart of <see cref="GetObject(int)"/>).</summary>
    /// <param name="reference">The reference value.</param>
    private PdfObject ResolveKitReference(PdfObject reference)
    {
        var id = new KitObjects.PdfObjectId(reference.RefNumber, reference.RefGeneration);
        if (_kitResolved.TryGetValue(id, out var cached))
        {
            return cached;
        }

        KitObjects.PdfObject resolved;
        try
        {
            resolved = _kit!.GetObject(id);
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitException(ex);
        }

        var bridged = ToCn(resolved);
        _kitResolved[id] = bridged;
        return bridged;
    }

    /// <summary>Fully decodes a bridged non-image stream through PdfKit.</summary>
    /// <param name="stream">The PdfKit stream.</param>
    private byte[] DecodeKitStream(KitObjects.PdfStream stream)
    {
        try
        {
            return stream.GetDecodedData(_kit);
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitException(ex);
        }
    }

    /// <summary>Gets the PdfKit dictionary behind a bridged dictionary or stream, or <see langword="null"/> when there is none.</summary>
    private KitObjects.PdfDictionary? ToKitDictionary(PdfObject? value) =>
        value is not null && _kitDictionaries.TryGetValue(value, out var dictionary) ? dictionary : null;

    /// <summary>Converts a matrix to PdfKit's (the six-number PDF form <c>a b c d e f</c>).</summary>
    private static Kit.PdfMatrix ToKitMatrix(Matrix3x2 m) => new(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);

    /// <summary>Converts a PdfKit matrix to a <see cref="Matrix3x2"/>.</summary>
    private static Matrix3x2 ToMatrix(Kit.PdfMatrix m) =>
        new((float)m.A, (float)m.B, (float)m.C, (float)m.D, (float)m.E, (float)m.F);

    /// <summary>
    ///     The options of every PdfKit interpreter run: the built-in path paints invisible-optional-content
    ///     and everything else regardless of layers, interprets Type 3 glyph procedures, and resets
    ///     transparency parameters at a transparency group.
    /// </summary>
    private static Kit.PdfInterpreterOptions KitInterpreterOptions { get; } = new()
    {
        SkipInvisibleText = false,
        SkipHiddenOptionalContent = false,
        InterpretType3Glyphs = true,
        ResetGroupTransparency = true,
        ReportOperations = true,
    };

    /// <summary>
    ///     Renders a page through PdfKit's interpreter and this class's rasterizer.
    /// </summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="surface">The destination surface (already cleared).</param>
    /// <param name="baseCtm">The base CTM mapping page space to device pixels.</param>
    private void ExecutePageWithPdfKit(int pageIndex, Surface surface, Matrix3x2 baseCtm)
    {
        KitIssues.Clear();
        KitInlineImagesSkipped = 0;
        ResetRenderState(surface, baseCtm, resources: null);
        var page = _kit!.Pages[pageIndex];
        _resources = ToCn(page.Resources);
        _kitRun = new KitRunState();
        _kitDevice = new KitRenderDevice(this);
        try
        {
            var interpreter = new Kit.PdfContentInterpreter(_kitDevice, KitInterpreterOptions, _kitCache);
            interpreter.Run(page, ToKitMatrix(baseCtm));
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitException(ex);
        }
        finally
        {
            _kitRun.DisposeGroups();
            _kitRun = null;
            _kitDevice = null;
        }
    }

    /// <summary>
    ///     Runs content in a fresh PdfKit interpreter nested inside the current event (a pattern cell or a
    ///     soft-mask group), sharing the font cache and the device but not the run state.
    /// </summary>
    /// <param name="run">Starts the nested run on the interpreter.</param>
    private void RunKitNested(Action<Kit.PdfContentInterpreter> run)
    {
        var savedRun = _kitRun;
        var nested = new KitRunState { NestedRoot = true };
        _kitRun = nested;
        try
        {
            run(new Kit.PdfContentInterpreter(_kitDevice!, KitInterpreterOptions, _kitCache));
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitException(ex);
        }
        finally
        {
            nested.DisposeGroups();
            _kitRun = savedRun;
        }
    }

    /// <summary>
    ///     The PdfKit counterpart of <see cref="ExecuteFormContent"/> for a soft-mask group: runs the
    ///     group's Form through a nested interpreter at the CTM of <see cref="_gs"/> (PdfKit applies the
    ///     form <c>/Matrix</c>, clips to the <c>/BBox</c> and resets the transparency parameters).
    /// </summary>
    /// <param name="formStream">The bridged Form XObject.</param>
    private void ExecuteFormContentWithPdfKit(PdfObject formStream)
    {
        if (_formNestingDepth >= MaxFormNestingDepth)
        {
            throw new InvalidDataException(
                $"Form XObject nesting exceeds the maximum supported depth of {MaxFormNestingDepth}.");
        }

        var kitForm = formStream.KitStream
            ?? throw new InvalidDataException("A Form XObject must be a stream.");
        var matrix = ToKitMatrix(_gs.CurrentTransform);
        _formNestingDepth++;
        try
        {
            RunKitNested(interpreter => interpreter.RunForm(kitForm, _kit!, matrix));
        }
        finally
        {
            _formNestingDepth--;
        }
    }

    /// <summary>
    ///     The PdfKit counterpart of <see cref="ExecuteOperators"/> for a tiling pattern cell: parses the
    ///     cell's content with PdfKit and runs it with the current resources at the CTM of
    ///     <see cref="_gs"/> (no form <c>/Matrix</c> and no <c>/BBox</c> clip, exactly like the built-in path).
    /// </summary>
    /// <param name="contentBytes">The decoded cell content.</param>
    private void ExecuteOperatorsWithPdfKit(byte[] contentBytes)
    {
        var operations = Kit.PdfContentParser.Parse(contentBytes);
        var resources = ToKitDictionary(_resources);
        var matrix = ToKitMatrix(_gs.CurrentTransform);
        RunKitNested(interpreter => interpreter.Run(operations, resources, _kit!, matrix));
    }

    /// <summary>The state of one PdfKit interpreter run (the page, or a nested pattern cell / soft-mask group).</summary>
    private sealed class KitRunState
    {
        /// <summary>Gets the clips saved by <c>q</c>, innermost last.</summary>
        internal Stack<ClipMask?> SavedClips { get; } = new();

        /// <summary>Gets the open content scopes, innermost last.</summary>
        internal Stack<KitScopeFrame> Frames { get; } = new();

        /// <summary>Gets or sets a value indicating whether the next scope is the root of a nested run (already composited by the caller).</summary>
        internal bool NestedRoot { get; set; }

        /// <summary>Gets or sets the number of open scopes inside a skipped subtree; <c>0</c> when painting.</summary>
        internal int SkipDepth { get; set; }

        /// <summary>Disposes the layer of every transparency group still open (a run abandoned by an exception).</summary>
        internal void DisposeGroups()
        {
            foreach (var frame in Frames)
            {
                frame.Group?.Layer.Dispose();
            }

            Frames.Clear();
        }
    }

    /// <summary>One open PdfKit content scope.</summary>
    private sealed class KitScopeFrame
    {
        /// <summary>Gets or sets the clip in effect when the scope began.</summary>
        internal ClipMask? SavedClip { get; set; }

        /// <summary>Gets or sets the resources in effect when the scope began.</summary>
        internal PdfObject? SavedResources { get; set; }

        /// <summary>Gets or sets the number of saved clips when the scope began.</summary>
        internal int ClipStackBase { get; set; }

        /// <summary>Gets or sets the transparency group being rendered into a layer, if the scope is one.</summary>
        internal KitGroup? Group { get; set; }

        /// <summary>Gets or sets a value indicating whether the scope started a skipped subtree.</summary>
        internal bool StartedSkip { get; set; }
    }

    /// <summary>A transparency group rendered into a scratch layer, composited when its scope ends.</summary>
    private sealed class KitGroup
    {
        /// <summary>Gets the surface the group is composited onto.</summary>
        internal required Surface Target { get; init; }

        /// <summary>Gets the layer the group's content is painted onto.</summary>
        internal required Surface Layer { get; init; }

        /// <summary>Gets the device region of the layer that can hold painted pixels.</summary>
        internal required LayerRegion Region { get; init; }

        /// <summary>Gets the constant opacity the group is composited with.</summary>
        internal required float Alpha { get; init; }

        /// <summary>Gets the blend mode the group is composited with.</summary>
        internal required PdfBlendMode Mode { get; init; }

        /// <summary>Gets the soft mask applied to the group, if any.</summary>
        internal required SoftMask? Mask { get; init; }
    }

    /// <summary>The state of the PdfKit run in progress.</summary>
    private KitRunState? _kitRun;

    /// <summary>The device receiving the events of every run of the render in progress.</summary>
    private KitRenderDevice? _kitDevice;

    /// <summary>The bridged colors of PdfKit color states.</summary>
    private readonly ConditionalWeakTable<Kit.PdfColorState, KitColor> _kitColors = [];

    /// <summary>The soft masks created from PdfKit soft masks (a <see langword="null"/> mask is remembered too).</summary>
    private readonly ConditionalWeakTable<Kit.PdfSoftMask, KitSoftMaskBox> _kitSoftMasks = [];

    /// <summary>A resolved PdfKit color state.</summary>
    private sealed class KitColor
    {
        /// <summary>Gets the color space.</summary>
        internal required PdfColorSpace Space { get; init; }

        /// <summary>Gets the color (the tint of an uncolored pattern, otherwise black, for a pattern space).</summary>
        internal required Canvas.Rgba32 Color { get; init; }

        /// <summary>Gets the resolved pattern, for a pattern space.</summary>
        internal ResolvedPattern? Pattern { get; init; }
    }

    /// <summary>Holds a possibly-null soft mask in a <see cref="ConditionalWeakTable{TKey, TValue}"/>.</summary>
    private sealed class KitSoftMaskBox(SoftMask? mask)
    {
        /// <summary>Gets the soft mask, or <see langword="null"/> when the dictionary was unusable.</summary>
        internal SoftMask? Mask { get; } = mask;
    }
}
