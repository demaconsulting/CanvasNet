using System.Numerics;
using System.Runtime.CompilerServices;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Drawing;
using Kit = DemaConsulting.PdfKit;
using KitObjects = DemaConsulting.PdfKit.Objects;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The PdfKit-driven render path: the document is opened with <c>DemaConsulting.PdfKit.Core</c>, whose
///     content interpreter drives this class's rasterizer (see <c>PdfDocument.PdfKit.Device.cs</c> for the event
///     adapter), and PdfKit objects are bridged into the small internal object model (see
///     <c>PdfDocument.ObjectModel.cs</c>) the color, function, shading, pattern and image readers consume.
/// </summary>
public sealed partial class PdfDocument
{
    /// <summary>The PdfKit document; owned (disposed) by this instance only when <see cref="_ownsKit"/> is set.</summary>
    private readonly Kit.PdfDocument _kit;

    /// <summary>
    ///     Whether this instance disposes <see cref="_kit"/>: <see langword="true"/> for a document opened from bytes
    ///     (<see cref="Open(Stream, string?)"/>), <see langword="false"/> for one that wraps a PdfKit document the caller
    ///     opened and owns (<see cref="Open(Kit.PdfDocument)"/>, and the decoding host of <c>PdfImageDecoder</c>).
    /// </summary>
    private readonly bool _ownsKit;

    /// <summary>The shared font cache of every PdfKit interpreter run of this document (page, pattern cells, soft-mask groups); dropped on dispose.</summary>
    private Kit.PdfInterpreterCache _kitCache = new();

    /// <summary>The PdfKit objects already bridged to this class's object model, by reference identity.</summary>
    private readonly Dictionary<object, PdfObject> _kitBridged = new(ReferenceEqualityComparer.Instance);

    /// <summary>The indirect objects already resolved through PdfKit.</summary>
    private readonly Dictionary<KitObjects.PdfObjectId, PdfObject> _kitResolved = [];

    /// <summary>The PdfKit dictionary (or stream) behind each bridged dictionary (or stream), so a bridged value can be handed back to PdfKit.</summary>
    private readonly Dictionary<PdfObject, KitObjects.PdfDictionary> _kitDictionaries = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    ///     The content issues PdfKit reported while rendering (all runs of the last render, cleared at the
    ///     start of every render). PdfKit tolerates malformed content and reports it; only the resource-limit
    ///     issues fail the render (see <c>KitReportIssue</c>), and the rest are kept here for diagnostics.
    /// </summary>
    internal List<Kit.PdfContentIssue> ContentIssues { get; } = [];

    /// <summary>
    ///     Initializes a new instance backed by an already-opened PdfKit document.
    /// </summary>
    /// <param name="kit">The PdfKit document.</param>
    /// <param name="ownsKit">Whether this instance disposes <paramref name="kit"/> when it is disposed.</param>
    /// <param name="readPages">
    ///     Whether to build the page list. <see langword="false"/> for the host of a single image decode, which never
    ///     renders a page and must not fail on a document without usable pages.
    /// </param>
    /// <exception cref="InvalidDataException">
    ///     <paramref name="readPages"/> is set and the document has no usable page, or PdfKit cannot build its page list.
    /// </exception>
    private PdfDocument(Kit.PdfDocument kit, bool ownsKit = true, bool readPages = true)
    {
        _kit = kit;
        _ownsKit = ownsKit;
        _pages = readPages ? BuildPageList(kit) : [];
    }

    /// <summary>
    ///     Creates the throw-away host the public image decoder runs the renderer's image pipeline on: it wraps a PdfKit
    ///     document it does not own, reads no page list, and keeps its own bridged-object caches, so a decode neither
    ///     shares state with another decode nor leaves any behind.
    /// </summary>
    /// <param name="kit">The caller's PdfKit document; never disposed by the host.</param>
    /// <returns>The host.</returns>
    internal static PdfDocument CreateImageHost(Kit.PdfDocument kit) => new(kit, ownsKit: false, readPages: false);

    /// <summary>
    ///     Drops every PdfKit cache and bridged object graph (decoded fonts, resolved objects, bridged colors and
    ///     soft masks) so nothing of the PdfKit document stays reachable from this instance; called by
    ///     <see cref="Dispose"/>.
    /// </summary>
    private void ReleaseKitCaches()
    {
        _kitCache = null!;
        _kitBridged.Clear();
        _kitResolved.Clear();
        _kitDictionaries.Clear();
        _kitFonts.Clear();
        _kitContentSizes.Clear();
        _kitFontSizes.Clear();
        _kitColors.Clear();
        _kitSoftMasks.Clear();
        _kitSoftMaskScopes.Clear();
        _kitRun = null;
        _kitDevice = null;
        _kitBudget = null;
    }

    /// <summary>
    ///     Maps a PdfKit exception to this class's documented contract:
    ///     <see cref="InvalidDataException"/> for a malformed document (or an exhausted resource limit) and
    ///     <see cref="UnsupportedImageFeatureException"/> for a password problem or an unsupported feature. The
    ///     mapping reads the stable <see cref="Kit.PdfException.Code"/> (a <see cref="Kit.PdfErrorCodes"/> constant),
    ///     never the message text: a missing password
    ///     (<see cref="Kit.PdfErrorCodes.EncryptionPasswordRequired"/>) and a wrong one
    ///     (<see cref="Kit.PdfErrorCodes.EncryptionPasswordIncorrect"/>) are told apart by their codes.
    /// </summary>
    /// <param name="exception">The PdfKit exception.</param>
    private static Exception MapKitException(Kit.PdfException exception) => exception switch
    {
        Kit.PdfPasswordException => new UnsupportedImageFeatureException(
            exception.Code == Kit.PdfErrorCodes.EncryptionPasswordIncorrect
                ? "pdf-encrypted-incorrect-password"
                : "pdf-encrypted-password-required",
            exception.Message),
        Kit.PdfUnsupportedFeatureException => new UnsupportedImageFeatureException("pdf-unsupported", exception.Message),
        _ => new InvalidDataException(exception.Message, exception),
    };

    /// <summary>
    ///     Maps a PdfKit exception raised <em>while rendering</em> (reading an object, decoding a stream, running
    ///     content) like <see cref="MapKitException"/>, except that a spent resource limit - PdfKit reports it as an
    ///     ordinary <see cref="Kit.PdfFormatException"/> whose <see cref="Kit.PdfException.Code"/> is a limit code
    ///     (<see cref="Kit.PdfErrorCodes.LimitExceeded"/> for a stream that decodes beyond the decoded-size bound or a
    ///     spent object-model limit, <see cref="Kit.PdfErrorCodes.LimitNestingDepth"/> for structures nested too deeply)
    ///     - becomes a <see cref="PdfRenderLimitException"/>, which no skip site swallows (see
    ///     <see cref="IsReaderFailure"/>). Any other PdfKit failure maps as usual and is data the skip site may leave
    ///     out.
    /// </summary>
    /// <param name="exception">The PdfKit exception.</param>
    private static Exception MapKitRenderException(Kit.PdfException exception) =>
        IsLimitCode(exception.Code) && !IsPredictorBound(exception)
            ? new PdfRenderLimitException(exception.Message, exception)
            : MapKitException(exception);

    /// <summary>
    ///     Determines whether a PdfKit limit exception is the bound on the row size of one stream's predictor
    ///     parameters rather than a budget of work. PdfKit reports both with <see cref="Kit.PdfErrorCodes.LimitExceeded"/>,
    ///     but a predictor whose <c>/Columns</c> or <c>/Colors</c> make the row absurdly large is one malformed object
    ///     that is rejected at once, without spending any work, so it is skipped like any other unreadable object
    ///     instead of failing the render. This is the one limit exception told apart by its message, because PdfKit has
    ///     no finer code for it yet.
    /// </summary>
    /// <param name="exception">A PdfKit exception whose code is a limit code.</param>
    private static bool IsPredictorBound(Kit.PdfException exception) =>
        exception.Message.Contains("predictor", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Determines whether a PdfKit error code reports a spent resource limit: a size or count limit
    ///     (<see cref="Kit.PdfErrorCodes.LimitExceeded"/>) or a nesting-depth limit
    ///     (<see cref="Kit.PdfErrorCodes.LimitNestingDepth"/>). The more-issues-than-allowed code
    ///     (<see cref="Kit.PdfErrorCodes.LimitIssues"/>) is not a limit on the work a document can demand, and is
    ///     tolerated.
    /// </summary>
    /// <param name="code">The code of a PdfKit exception or content issue.</param>
    private static bool IsLimitCode(string code) =>
        code is Kit.PdfErrorCodes.LimitExceeded or Kit.PdfErrorCodes.LimitDecodedSize or Kit.PdfErrorCodes.LimitNestingDepth;

    /// <summary>
    ///     Builds the page list of a PdfKit document: the displayed size is that of the page's crop box
    ///     (clipped to its media box), as viewers show it, swapped for a rotation of 90 or 270 degrees.
    /// </summary>
    /// <param name="kit">The PdfKit document.</param>
    /// <returns>The pages, in document order; <see cref="_pageBoxes"/> is filled in lock-step.</returns>
    /// <exception cref="InvalidDataException">The document has no usable page, or PdfKit cannot build its page list.</exception>
    private List<PdfPageInfo> BuildPageList(Kit.PdfDocument kit)
    {
        var pages = new List<PdfPageInfo>();
        try
        {
            foreach (var page in kit.Pages)
            {
                var box = page.CropBox;
                var x0 = Math.Min(box.Left, box.Right);
                var y0 = Math.Min(box.Bottom, box.Top);
                var width = Math.Abs(box.Right - box.Left);
                var height = Math.Abs(box.Top - box.Bottom);
                var rotation = ((page.Rotation % 360) + 360) % 360;
                var (displayWidth, displayHeight) = rotation is 90 or 270 ? (height, width) : (width, height);
                pages.Add(new PdfPageInfo((int)Math.Round(displayWidth), (int)Math.Round(displayHeight), rotation));
                _pageBoxes.Add((x0, y0, width, height));
            }
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitException(ex);
        }

        return pages.Count == 0 ? throw CreateNoPagesException() : pages;
    }

    /// <summary>The <see cref="Exception.Data"/> key under which <see cref="InvalidDataException"/> failures of <see cref="PdfDocument"/> carry a stable code.</summary>
    internal const string ErrorCodeKey = "Code";

    /// <summary>The stable code of the failure of a document that has no usable pages (<c>Data["Code"]</c>).</summary>
    internal const string NoPagesCode = "pdf-no-pages";

    /// <summary>
    ///     Creates the exception for a document that has no usable pages (a valid PDF whose page tree lists no page, or
    ///     none that can be reached): an <see cref="InvalidDataException"/> whose <see cref="Exception.Data"/> entry
    ///     <c>"Code"</c> is the stable code <c>pdf-no-pages</c>, so a caller can tell it from other unreadable-input
    ///     failures without parsing the message.
    /// </summary>
    /// <returns>The exception to throw.</returns>
    private static InvalidDataException CreateNoPagesException()
    {
        var exception = new InvalidDataException("The document has no usable pages.");
        exception.Data[ErrorCodeKey] = NoPagesCode;
        return exception;
    }

    /// <summary>
    ///     Builds the initial current transformation matrix (CTM) for a page, mapping PDF user-space points
    ///     (relative to the un-rotated crop box) to device pixel-space points (origin top-left, x right, y down,
    ///     extent <paramref name="width"/> x <paramref name="height"/> pixels).
    /// </summary>
    /// <param name="x0">The crop box's lower-left corner X coordinate.</param>
    /// <param name="y0">The crop box's lower-left corner Y coordinate.</param>
    /// <param name="boxWidth">The raw (pre-rotation-swap) crop box width.</param>
    /// <param name="boxHeight">The raw (pre-rotation-swap) crop box height.</param>
    /// <param name="rotation">The page's normalized effective rotation: <c>0</c>, <c>90</c>, <c>180</c>, or <c>270</c>.</param>
    /// <param name="width">The caller-requested render width, in pixels.</param>
    /// <param name="height">The caller-requested render height, in pixels.</param>
    /// <returns>The base CTM, before any content-stream <c>cm</c> operator is composed onto it.</returns>
    private static Matrix3x2 BuildBaseCtm(
        double x0,
        double y0,
        double boxWidth,
        double boxHeight,
        int rotation,
        int width,
        int height)
    {
        // Step A: exact-multiples-of-90-degrees rotation+flip, built from literal {0, +-1}
        // components rather than Matrix3x2.CreateRotation, to avoid floating-point trig noise
        // (cos(90 degrees) ~ 6.12e-17) for an operation that must be exact. Each case also flips
        // the PDF's y-up user space into device's y-down pixel space, and translates the rotated
        // box into [0, displayWidth] x [0, displayHeight].
        var (rotationFlip, displayWidth, displayHeight) = rotation switch
        {
            0 => (new Matrix3x2(1, 0, 0, -1, 0, (float)boxHeight), boxWidth, boxHeight),
            90 => (new Matrix3x2(0, 1, 1, 0, 0, 0), boxHeight, boxWidth),
            180 => (new Matrix3x2(-1, 0, 0, 1, (float)boxWidth, 0), boxWidth, boxHeight),
            270 => (new Matrix3x2(0, -1, -1, 0, (float)boxHeight, (float)boxWidth), boxHeight, boxWidth),
            _ => throw new InvalidOperationException($"Unreachable: unnormalized rotation {rotation}."),
        };

        // Step B: independent X/Y stretch mapping the page-point display size to the caller's
        // requested pixel size - Render's own documented contract uses width/height exactly as
        // given, never clamped or aspect-corrected.
        var scaleX = displayWidth.Equals(0d) ? 1f : (float)(width / displayWidth);
        var scaleY = displayHeight.Equals(0d) ? 1f : (float)(height / displayHeight);
        var scale = Matrix3x2.CreateScale(scaleX, scaleY);

        return Matrix3x2.CreateTranslation((float)-x0, (float)-y0) * rotationFlip * scale;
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
        var bridged = PdfObject.FromStream(entries);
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
                throw MapKitRenderException(ex);
            }

            ApplyImageDecodeResult(bridged, decoded);
        }

        return bridged;
    }

    /// <summary>
    ///     Hands a bridged image stream PdfKit's partially decoded bytes and rewrites its <c>/Filter</c> and
    ///     <c>/DecodeParms</c> to the filters PdfKit left for the pixel decoders. Shared by the image XObjects the
    ///     renderer meets (<see cref="ToCnStream"/>) and by the images the public image decoder is handed
    ///     (<c>PdfDocument.ImageExport.cs</c>), so both feed the pixel decoders exactly the same shape.
    /// </summary>
    /// <param name="bridged">The bridged image stream whose entries are the image dictionary's.</param>
    /// <param name="decoded">The result of decoding the image data up to its first image compression filter.</param>
    private void ApplyImageDecodeResult(PdfObject bridged, KitObjects.PdfStreamDecodeResult decoded)
    {
        var entries = bridged.Entries;
        bridged.KitData = decoded.Data.ToArray();
        entries.Remove("Filter");
        entries.Remove("DecodeParms");
        if (decoded.RemainingFilters.Count > 0)
        {
            entries["Filter"] = PdfObject.FromArray([.. decoded.RemainingFilters.Select(f => PdfObject.FromName(f.Value))]);
            entries["DecodeParms"] = PdfObject.FromArray([.. decoded.RemainingDecodeParms.Select(ToCn)]);
        }
    }

    /// <summary>Resolves an indirect reference through PdfKit.</summary>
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
            resolved = _kit.GetObject(id);
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitRenderException(ex);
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
            throw MapKitRenderException(ex);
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
    ///     The options of every PdfKit interpreter run: content is painted regardless of optional-content
    ///     layers (hidden layers are reported, not skipped), invisible text is reported (and ignored by the
    ///     adapter), Type 3 glyph procedures are interpreted, and transparency parameters are reset at a
    ///     transparency group. Operations are reported (the render budget counts them).
    /// </summary>
    private static Kit.PdfInterpreterOptions DefaultKitInterpreterOptions { get; } = new()
    {
        SkipInvisibleText = false,
        SkipHiddenOptionalContent = false,
        InterpretType3Glyphs = true,
        ResetGroupTransparency = true,
        ReportOperations = true,
    };

    /// <summary>
    ///     The resource limits of one render (operations, glyphs, images, shadings, path segments, content bytes and
    ///     values, and font bytes), applied to the page and to every nested run together (see
    ///     <see cref="KitBudget"/>). Defaults to PdfKit's own limits; settable so tests can lower them.
    /// </summary>
    internal Kit.PdfInterpreterOptions RenderLimits { get; set; } = DefaultKitInterpreterOptions;

    /// <summary>
    ///     Resets every piece of per-render state (destination surface, resources, paint state, the Form
    ///     nesting-depth and recursion counters) ahead of a page's top-level content.
    /// </summary>
    /// <param name="surface">The destination surface every painting event draws onto.</param>
    /// <param name="baseCtm">The initial current transformation matrix.</param>
    private void ResetRenderState(Surface surface, Matrix3x2 baseCtm)
    {
        _surface = surface;
        _resources = null;
        _gs = new GraphicsState { CurrentTransform = baseCtm };
        _pageInitialCtm = baseCtm;
        _formNestingDepth = 0;
        _colorSpaceRecursionDepth = 0;
        _functionRecursionDepth = 0;
    }

    /// <summary>
    ///     Renders a page through PdfKit's interpreter and this class's rasterizer.
    /// </summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="surface">The destination surface (already cleared).</param>
    /// <param name="baseCtm">The base CTM mapping page space to device pixels.</param>
    private void ExecutePage(int pageIndex, Surface surface, Matrix3x2 baseCtm)
    {
        ContentIssues.Clear();
        _renderNotes.Clear();
        ResetRenderState(surface, baseCtm);
        var page = _kit.Pages[pageIndex];
        _resources = ToCn(page.Resources);
        _kitRun = new KitRunState();
        _kitDevice = new KitRenderDevice(this);
        _kitBudget = new KitBudget(RenderLimits, MaxImageWork);
        _inlineImageCache.Clear();
        _inlineImageCacheBytes = 0;
        LastRenderImageWork = 0;
        InlineImageDecodeCount = 0;
        try
        {
            // The page's own content is what the run is limited on, so the run starts with the full limits and the
            // page's content is charged to what the nested runs may use
            var interpreter = new Kit.PdfContentInterpreter(_kitDevice, _kitBudget.Remaining(), _kitCache);
            _kitBudget.ChargeContent(MeasureKitPage(page));
            interpreter.Run(page, ToKitMatrix(baseCtm));
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitRenderException(ex);
        }
        finally
        {
            _kitRun.DisposeGroups();
            _kitRun = null;
            _kitDevice = null;
            LastRenderImageWork = _kitBudget.ImageWork;
            _kitBudget = null;
            _inlineImageCache.Clear();
            _inlineImageCacheBytes = 0;
        }
    }

    /// <summary>
    ///     Runs content in a fresh PdfKit interpreter nested inside the current event (a pattern cell or a
    ///     soft-mask group), sharing the font cache, the device and the render-wide budget (the nested run is
    ///     given only what the render has left, before its own root content is charged to the budget) but not the
    ///     run state.
    /// </summary>
    /// <param name="root">The measured size of the content the run starts with.</param>
    /// <param name="run">Starts the nested run on the interpreter.</param>
    private void RunKitNested(KitContentSize root, Action<Kit.PdfContentInterpreter> run)
    {
        var savedRun = _kitRun;
        var nested = new KitRunState { NestedRoot = true };
        _kitRun = nested;
        try
        {
            var interpreter = new Kit.PdfContentInterpreter(_kitDevice!, _kitBudget!.Remaining(), _kitCache);
            _kitBudget.ChargeContent(root);
            run(interpreter);
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitRenderException(ex);
        }
        finally
        {
            nested.DisposeGroups();
            _kitRun = savedRun;
        }
    }

    /// <summary>
    ///     Executes a soft-mask group's Form XObject as a nested interpreter run: runs the group's Form
    ///     through a nested interpreter at the CTM of <see cref="_gs"/> (PdfKit applies the
    ///     form <c>/Matrix</c>, clips to the <c>/BBox</c> and resets the transparency parameters).
    /// </summary>
    /// <param name="formStream">The bridged Form XObject.</param>
    /// <exception cref="PdfRenderLimitException">The nesting depth is exceeded (a resource limit, so it is never skipped).</exception>
    /// <exception cref="InvalidDataException">PdfKit cannot read the Form, or the value is not a stream.</exception>
    private void ExecuteFormContent(PdfObject formStream)
    {
        if (_formNestingDepth >= MaxFormNestingDepth)
        {
            throw new PdfRenderLimitException(
                $"Form XObject nesting exceeds the maximum supported depth of {MaxFormNestingDepth}.");
        }

        var kitForm = formStream.KitStream
            ?? throw new InvalidDataException("A Form XObject must be a stream.");
        var size = MeasureKitStream(kitForm);
        kitForm = WithInheritedResources(kitForm);
        var matrix = ToKitMatrix(_gs.CurrentTransform);
        _formNestingDepth++;
        try
        {
            RunKitNested(size, interpreter => interpreter.RunForm(kitForm, _kit, matrix));
        }
        finally
        {
            _formNestingDepth--;
        }
    }

    /// <summary>
    ///     Gives a Form XObject that has no <c>/Resources</c> of its own the resources in effect where it is
    ///     invoked (ISO 32000-1 8.10.2: such a form uses the resources of the content stream that invokes it; for
    ///     a soft mask's group, those in effect at the <c>gs</c> that set the mask). PdfKit's direct
    ///     <c>RunForm</c> uses no resources for such a form, so a copy of the form carrying the inherited
    ///     resources is run instead; a form with its own <c>/Resources</c> is returned unchanged.
    /// </summary>
    /// <param name="form">The Form XObject stream.</param>
    /// <returns>The form to run.</returns>
    private KitObjects.PdfStream WithInheritedResources(KitObjects.PdfStream form) =>
        form.Dictionary.ContainsKey("Resources") ? form : WithResources(form, ToKitDictionary(_resources));

    /// <summary>Returns a copy of a stream that carries the given resources, or the stream itself when there are none.</summary>
    /// <param name="stream">The content stream.</param>
    /// <param name="resources">The resources to give it, or <see langword="null"/>.</param>
    /// <returns>The stream to run.</returns>
    private static KitObjects.PdfStream WithResources(KitObjects.PdfStream stream, KitObjects.PdfDictionary? resources)
    {
        if (resources is null)
        {
            return stream;
        }

        var dictionary = new KitObjects.PdfDictionary();
        foreach (var (key, value) in stream.Dictionary)
        {
            dictionary[key] = value;
        }

        dictionary["Resources"] = resources;
        return new KitObjects.PdfStream(dictionary, stream.EncodedData);
    }

    /// <summary>
    ///     Executes a tiling pattern cell's content: parses it with PdfKit and runs it with the current
    ///     resources at the CTM of <see cref="_gs"/> in a nested interpreter (no form <c>/Matrix</c> and no
    ///     <c>/BBox</c> clip).
    /// </summary>
    /// <param name="contentBytes">The decoded cell content.</param>
    private void ExecuteOperators(byte[] contentBytes)
    {
        List<Kit.PdfContentOperation> operations;
        try
        {
            operations = [.. Kit.PdfContentParser.Parse(contentBytes)];
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitRenderException(ex);
        }

        var resources = ToKitDictionary(_resources);
        var matrix = ToKitMatrix(_gs.CurrentTransform);
        var size = new KitContentSize(contentBytes.Length, ContentValueUnits(operations));
        RunKitNested(size, interpreter => interpreter.Run(operations, resources, _kit, matrix));
    }

    /// <summary>The state of one PdfKit interpreter run (the page, or a nested pattern cell / soft-mask group).</summary>
    private sealed class KitRunState
    {
        /// <summary>Gets the clips saved by <c>q</c>, innermost last.</summary>
        internal Stack<ClipMask?> SavedClips { get; } = new();

        /// <summary>Gets the open content scopes, innermost last.</summary>
        internal Stack<KitScopeFrame> Frames { get; } = new();

        /// <summary>Gets the Forms and glyph procedures of this run already charged to the render budget (PdfKit decodes each once per run).</summary>
        internal HashSet<object> ChargedStreams { get; } = new(ReferenceEqualityComparer.Instance);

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

    /// <summary>The resources in effect where each PdfKit soft mask was set (see <see cref="NoteKitSoftMaskScope"/>).</summary>
    private readonly ConditionalWeakTable<Kit.PdfSoftMask, KitSoftMaskScope> _kitSoftMaskScopes = [];

    /// <summary>Holds the possibly-null resources of the scope that set a soft mask in a <see cref="ConditionalWeakTable{TKey, TValue}"/>.</summary>
    private sealed class KitSoftMaskScope(PdfObject? resources)
    {
        /// <summary>Gets the resources, or <see langword="null"/> when the scope had none.</summary>
        internal PdfObject? Resources { get; } = resources;
    }

    /// <summary>A resolved PdfKit color state.</summary>
    private sealed class KitColor
    {
        /// <summary>Gets the color space.</summary>
        internal required PdfColorSpace Space { get; init; }

        /// <summary>Gets the color (the tint of an uncolored pattern, otherwise black, for a pattern space).</summary>
        internal required Canvas.Rgba32 Color { get; init; }

        /// <summary>Gets the resolved pattern, for a pattern space.</summary>
        internal ResolvedPattern? Pattern { get; init; }

        /// <summary>Gets a value indicating whether the color can be painted with; <see langword="false"/> when it could not be resolved and nothing stands in for it.</summary>
        internal bool Paintable { get; init; } = true;
    }

    /// <summary>Holds a possibly-null soft mask in a <see cref="ConditionalWeakTable{TKey, TValue}"/>.</summary>
    private sealed class KitSoftMaskBox(SoftMask? mask)
    {
        /// <summary>Gets the soft mask, or <see langword="null"/> when the dictionary was unusable.</summary>
        internal SoftMask? Mask { get; } = mask;
    }
}
