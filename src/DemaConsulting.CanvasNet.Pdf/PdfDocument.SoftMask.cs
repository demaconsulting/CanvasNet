using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Geometry;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The most soft-mask computations that may be in progress at once: a mask group whose own
    ///     content sets a further soft mask (which may name the same group again) stops being
    ///     honored beyond this depth instead of recursing, so a self-referencing mask cannot fail
    ///     the render or exhaust the stack. Kept below <see cref="MaxFormNestingDepth"/>.
    /// </summary>
    private const int MaxSoftMaskNestingDepth = 4;

    /// <summary>The number of soft-mask computations currently in progress (see <see cref="MaxSoftMaskNestingDepth"/>).</summary>
    private int _softMaskDepth;

    /// <summary>
    ///     An ExtGState soft mask (ISO 32000-1 &#xA7;11.6.5.2): the parsed <c>/SMask</c> dictionary,
    ///     the coordinate system captured when <c>gs</c> ran, and - once first needed - the
    ///     device-space mask values.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Instances are immutable apart from the lazily filled result, and are shared by
    ///         reference across <c>q</c>/<c>Q</c> copies of the graphics state, so the mask is
    ///         computed at most once per <c>gs</c>. The values are a plain byte array of the size of
    ///         the mask region (never more than one byte per device pixel, a quarter of a scratch
    ///         layer), so nothing needs disposing: the scratch layer the mask group is rendered
    ///         into goes straight back to the layer pool and is released with it when the render
    ///         ends.
    ///     </para>
    /// </remarks>
    private sealed class SoftMask
    {
        /// <summary>Gets the mask's group Form XObject (<c>/G</c>).</summary>
        internal required PdfObject Group { get; init; }

        /// <summary>Gets a value indicating whether the mask is a <c>/Luminosity</c> mask (otherwise an <c>/Alpha</c> mask).</summary>
        internal required bool IsLuminosity { get; init; }

        /// <summary>Gets the opaque backdrop color (<c>/BC</c>, black by default) a luminosity group is composited over.</summary>
        internal required Rgba32 Backdrop { get; init; }

        /// <summary>Gets the 256-entry transfer table (<c>/TR</c>), or <see langword="null"/> for the identity.</summary>
        internal required byte[]? Transfer { get; init; }

        /// <summary>Gets the CTM current when <c>gs</c> ran; the mask group is rendered under it, not under the CTM at paint time.</summary>
        internal required Matrix3x2 Ctm { get; init; }

        /// <summary>Gets the resource dictionary current when <c>gs</c> ran, inherited by a mask group without its own.</summary>
        internal required PdfObject? Resources { get; init; }

        /// <summary>Gets or sets a value indicating whether the mask has been computed (successfully or not).</summary>
        internal bool Computed { get; set; }

        /// <summary>Gets or sets a value indicating whether the computed mask can be applied.</summary>
        internal bool Usable { get; set; }

        /// <summary>Gets or sets the width, in pixels, of the surface the mask was computed for.</summary>
        internal int Width { get; set; }

        /// <summary>Gets or sets the height, in pixels, of the surface the mask was computed for.</summary>
        internal int Height { get; set; }

        /// <summary>Gets or sets the device pixel region <see cref="Values"/> covers; empty when the whole surface has the <see cref="Outside"/> value.</summary>
        internal LayerRegion Region { get; set; }

        /// <summary>Gets or sets the mask values (<c>0</c>..<c>255</c>) for the pixels of <see cref="Region"/>, row by row.</summary>
        internal byte[]? Values { get; set; }

        /// <summary>Gets or sets the mask value of every pixel outside <see cref="Region"/>.</summary>
        internal byte Outside { get; set; }

        /// <summary>Returns the mask value at a device pixel.</summary>
        /// <param name="x">The column.</param>
        /// <param name="y">The row.</param>
        internal byte ValueAt(int x, int y)
        {
            if (Values is null || x < Region.Left || x >= Region.Right || y < Region.Top || y >= Region.Bottom)
            {
                return Outside;
            }

            return Values[((y - Region.Top) * (Region.Right - Region.Left)) + (x - Region.Left)];
        }
    }

    /// <summary>
    ///     Applies the <c>/SMask</c> entry of an ExtGState parameter dictionary: the name
    ///     <c>None</c> clears the soft mask; a mask dictionary (<c>/S</c> <c>Luminosity</c> or
    ///     <c>Alpha</c>, <c>/G</c> a Form XObject, optional <c>/BC</c> and <c>/TR</c>) sets it,
    ///     capturing the current CTM and resources.
    /// </summary>
    /// <param name="parameters">The resolved parameter dictionary.</param>
    /// <remarks>
    ///     Deliberately lenient, like the rest of <c>gs</c>: a mask dictionary that is malformed (an
    ///     unknown or missing <c>/S</c>, a missing or non-Form <c>/G</c>, a malformed <c>/Matrix</c>
    ///     in the group) is treated as no mask and clears the soft mask; an entry that is neither a
    ///     name nor a dictionary, or a name other than <c>None</c>, leaves it unchanged. A malformed
    ///     <c>/BC</c> falls back to black and an unusable <c>/TR</c> to the identity.
    /// </remarks>
    private void ApplySoftMaskEntry(PdfObject parameters)
    {
        var entry = TryResolve(parameters.Get("SMask"));
        if (entry is { Kind: PdfKind.Name, Text: "None" })
        {
            _gs.SoftMask = null;
        }
        else if (entry is { Kind: PdfKind.Dictionary })
        {
            _gs.SoftMask = TryCreateSoftMask(entry, _gs.CurrentTransform, _resources);
        }
    }

    /// <summary>Parses a soft-mask dictionary, capturing the given CTM and resources.</summary>
    /// <param name="dictionary">The resolved <c>/SMask</c> dictionary.</param>
    /// <param name="ctm">The CTM the mask group is rendered under (the CTM current when <c>gs</c> ran).</param>
    /// <param name="resources">The resources current when <c>gs</c> ran.</param>
    /// <returns>The soft mask, or <see langword="null"/> when the dictionary is malformed.</returns>
    private SoftMask? TryCreateSoftMask(PdfObject dictionary, Matrix3x2 ctm, PdfObject? resources)
    {
        var type = TryResolve(dictionary.Get("S"));
        if (type is not { Kind: PdfKind.Name, Text: "Luminosity" or "Alpha" })
        {
            return null;
        }

        var group = TryResolve(dictionary.Get("G"));
        if (group is not { Kind: PdfKind.Stream }
            || TryResolve(group.Get("Subtype")) is not { Kind: PdfKind.Name, Text: "Form" })
        {
            return null;
        }

        try
        {
            ReadFormMatrix(group);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        var isLuminosity = type.Text == "Luminosity";
        return new SoftMask
        {
            Group = group,
            IsLuminosity = isLuminosity,
            Backdrop = isLuminosity ? ReadSoftMaskBackdrop(dictionary, group) : new Rgba32(0, 0, 0, 255),
            Transfer = ReadSoftMaskTransfer(dictionary.Get("TR")),
            Ctm = ctm,
            Resources = resources,
        };
    }

    /// <summary>
    ///     Reads the <c>/BC</c> backdrop color in the group's color space (<c>/Group</c>/<c>/CS</c>,
    ///     or by component count when the group declares none) and converts it to RGB like every
    ///     other color; black when absent or unusable.
    /// </summary>
    /// <param name="dictionary">The resolved <c>/SMask</c> dictionary.</param>
    /// <param name="group">The resolved group Form XObject.</param>
    private Rgba32 ReadSoftMaskBackdrop(PdfObject dictionary, PdfObject group)
    {
        var black = new Rgba32(0, 0, 0, 255);
        var entry = TryResolve(dictionary.Get("BC"));
        if (entry is not { Kind: PdfKind.Array })
        {
            return black;
        }

        var components = new List<double>(entry.Items.Count);
        foreach (var item in entry.Items)
        {
            var number = TryResolve(item);
            if (number is not { Kind: PdfKind.Number } || !double.IsFinite(number.Number))
            {
                return black;
            }

            components.Add(number.Number);
        }

        var colorSpace = ResolveSoftMaskColorSpace(group, components.Count);
        if (colorSpace is null || colorSpace.Kind == PdfColorSpace.Family.Pattern
            || ComponentCount(colorSpace) != components.Count)
        {
            return black;
        }

        try
        {
            var color = ColorFromComponents(colorSpace, components);
            return new Rgba32(color.R, color.G, color.B, 255);
        }
        catch (Exception ex) when (ex is InvalidDataException or UnsupportedImageFeatureException)
        {
            // A Separation/DeviceN tint transform that fails when evaluated is as unusable as a bad space.
            return black;
        }
    }

    /// <summary>
    ///     Resolves the color space the <c>/BC</c> components are expressed in: the group's
    ///     <c>/CS</c>, otherwise a device space chosen by component count.
    /// </summary>
    /// <param name="group">The resolved group Form XObject.</param>
    /// <param name="componentCount">The number of <c>/BC</c> components.</param>
    /// <returns>The color space, or <see langword="null"/> when there is none that fits.</returns>
    private PdfColorSpace? ResolveSoftMaskColorSpace(PdfObject group, int componentCount)
    {
        var groupDictionary = TryResolve(group.Get("Group"));
        var cs = groupDictionary is { Kind: PdfKind.Dictionary } ? TryResolve(groupDictionary.Get("CS")) : null;
        if (cs is not null)
        {
            // A named /CS is looked up in the mask group's own /Resources (the invoking resources
            // when the group declares none, as for every Form), not in the invoking page or form.
            var savedResources = _resources;
            var ownResources = TryResolve(group.Get("Resources"));
            if (ownResources is { Kind: PdfKind.Dictionary })
            {
                _resources = ownResources;
            }

            try
            {
                return ResolveColorSpaceValue(cs);
            }
            catch (Exception ex) when (ex is InvalidDataException or UnsupportedImageFeatureException)
            {
                return null;
            }
            finally
            {
                _resources = savedResources;
            }
        }

        return componentCount switch
        {
            1 => PdfColorSpace.DeviceGray,
            3 => PdfColorSpace.DeviceRGB,
            4 => PdfColorSpace.DeviceCMYK,
            _ => null,
        };
    }

    /// <summary>
    ///     Reads the <c>/TR</c> transfer function into a 256-entry table: a name (<c>Identity</c>
    ///     or <c>Default</c>) or any function this unit cannot evaluate yields the identity
    ///     (<see langword="null"/>); a function of type 0, 2, 3 or 4 is sampled.
    /// </summary>
    /// <param name="entry">The <c>/TR</c> entry, or <see langword="null"/>.</param>
    private byte[]? ReadSoftMaskTransfer(PdfObject? entry)
    {
        var resolved = TryResolve(entry);
        if (entry is null || resolved is not { Kind: PdfKind.Dictionary or PdfKind.Stream })
        {
            return null;
        }

        try
        {
            var function = ResolveFunctionGeneric(entry);
            if (function.OutputCount < 1)
            {
                return null;
            }

            var table = new byte[256];
            for (var i = 0; i < table.Length; i++)
            {
                var output = function.Evaluate(i / 255.0);
                if (output.Length < 1 || !double.IsFinite(output[0]))
                {
                    return null;
                }

                table[i] = ComponentToByte(output[0]);
            }

            return table;
        }
        catch (Exception ex) when (ex is InvalidDataException or UnsupportedImageFeatureException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Gets the current soft mask when there is one that can be applied to the current
    ///     surface, computing it on first use.
    /// </summary>
    /// <returns>The computed mask, or <see langword="null"/> when there is none or it cannot apply.</returns>
    private SoftMask? ActiveSoftMask()
    {
        var mask = _gs.SoftMask;
        if (mask is null)
        {
            return null;
        }

        if (!mask.Computed)
        {
            ComputeSoftMask(mask);
        }

        return mask.Usable && mask.Width == _surface.Width && mask.Height == _surface.Height ? mask : null;
    }

    /// <summary>
    ///     Computes a soft mask's device-space values for the current surface: renders the mask
    ///     group with <see cref="RenderGroupToLayer"/> under the CTM captured at <c>gs</c> (a
    ///     luminosity group over its backdrop color), converts the layer to mask values, applies the
    ///     transfer table, and gives the layer back to the pool.
    /// </summary>
    /// <param name="mask">The mask to compute.</param>
    /// <remarks>
    ///     The mask is computed in the middle of whatever painting operator needed it, so the
    ///     interpreter state a nested content stream would clobber (the path under construction and
    ///     the text matrices) is saved and restored around the rendering, as it is for tiling
    ///     patterns. The group renders under a fresh default graphics state - no clip, no soft
    ///     mask of its own at the start. Beyond <see cref="MaxSoftMaskNestingDepth"/> the mask is
    ///     left unusable (not applied).
    /// </remarks>
    private void ComputeSoftMask(SoftMask mask)
    {
        mask.Computed = true;
        if (_softMaskDepth >= MaxSoftMaskNestingDepth)
        {
            return;
        }

        mask.Width = _surface.Width;
        mask.Height = _surface.Height;
        var outside = mask.IsLuminosity
            ? ComponentToByte(Luminosity(new Vector3(mask.Backdrop.R, mask.Backdrop.G, mask.Backdrop.B) / 255f))
            : (byte)0;
        mask.Outside = ApplyTransfer(mask.Transfer, outside);

        var savedResources = _resources;
        var savedGs = _gs;
        var savedGsStack = _gsStack;
        var savedPathBuilder = _pathBuilder;
        var savedCurrentPoint = _currentPoint;
        var savedSubpathStart = _subpathStart;
        var savedHasOpenSubpath = _hasOpenSubpath;
        var savedTextMatrix = _textMatrix;
        var savedLineMatrix = _lineMatrix;
        _softMaskDepth++;
        Surface? layer;
        LayerRegion region;
        try
        {
            _resources = mask.Resources;
            _gs = new GraphicsState { CurrentTransform = mask.Ctm };
            _gsStack = new Stack<GraphicsState>();
            _pathBuilder = new PathBuilder();
            _currentPoint = default;
            _subpathStart = default;
            _hasOpenSubpath = false;
            layer = RenderGroupToLayer(mask.Group, mask.IsLuminosity ? mask.Backdrop : null, out region);
        }
        finally
        {
            _softMaskDepth--;
            _resources = savedResources;
            _gs = savedGs;
            _gsStack = savedGsStack;
            _pathBuilder = savedPathBuilder;
            _currentPoint = savedCurrentPoint;
            _subpathStart = savedSubpathStart;
            _hasOpenSubpath = savedHasOpenSubpath;
            _textMatrix = savedTextMatrix;
            _lineMatrix = savedLineMatrix;
        }

        if (layer is not null)
        {
            ExtractSoftMaskValues(mask, layer, region);
            ReturnLayer(layer);
        }

        mask.Usable = true;
    }

    /// <summary>Converts the rendered mask group into per-pixel mask values (luminosity of the composite, or alpha).</summary>
    /// <param name="mask">The mask receiving <see cref="SoftMask.Region"/> and <see cref="SoftMask.Values"/>.</param>
    /// <param name="layer">The layer the group was rendered into.</param>
    /// <param name="region">The region of <paramref name="layer"/> that can hold rendered pixels.</param>
    private static void ExtractSoftMaskValues(SoftMask mask, Surface layer, LayerRegion region)
    {
        var width = region.Right - region.Left;
        var values = new byte[width * (region.Bottom - region.Top)];
        for (var y = region.Top; y < region.Bottom; y++)
        {
            var row = layer.GetRowSpan(y);
            var offset = (y - region.Top) * width;
            for (var x = region.Left; x < region.Right; x++)
            {
                var pixel = row[x];
                var value = mask.IsLuminosity
                    ? ComponentToByte(Luminosity(new Vector3(pixel.R, pixel.G, pixel.B) / 255f))
                    : pixel.A;
                values[offset + x - region.Left] = ApplyTransfer(mask.Transfer, value);
            }
        }

        mask.Region = region;
        mask.Values = values;
    }

    /// <summary>Maps a mask value through the transfer table; the identity when there is none.</summary>
    private static byte ApplyTransfer(byte[]? transfer, byte value) => transfer is null ? value : transfer[value];

    /// <summary>
    ///     Multiplies the alpha of every pixel of <paramref name="region"/> in <paramref name="layer"/>
    ///     by the soft-mask value at that pixel.
    /// </summary>
    /// <param name="mask">The computed mask.</param>
    /// <param name="layer">The layer holding one painted object (straight alpha).</param>
    /// <param name="region">The region of the layer that can hold painted pixels.</param>
    private static void ApplyGsSoftMask(SoftMask mask, Surface layer, LayerRegion region)
    {
        for (var y = region.Top; y < region.Bottom; y++)
        {
            var row = layer.GetRowSpan(y);
            for (var x = region.Left; x < region.Right; x++)
            {
                var pixel = row[x];
                if (pixel.A == 0)
                {
                    continue;
                }

                var value = mask.ValueAt(x, y);
                if (value == 255)
                {
                    continue;
                }

                row[x] = value == 0
                    ? default
                    : new Rgba32(pixel.R, pixel.G, pixel.B, (byte)(((pixel.A * value) + 127) / 255));
            }
        }
    }
}
