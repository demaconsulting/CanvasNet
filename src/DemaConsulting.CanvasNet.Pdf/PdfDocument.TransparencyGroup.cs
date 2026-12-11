using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Determines whether a Form XObject is a transparency group: its <c>/Group</c> entry is a
    ///     dictionary whose <c>/S</c> is the name <c>Transparency</c> (ISO 32000-1 &#xA7;11.6.6).
    /// </summary>
    /// <param name="formStream">The already-resolved <c>/Subtype /Form</c> stream object.</param>
    /// <returns><see langword="true"/> when the Form is a transparency group.</returns>
    private bool IsTransparencyGroup(PdfObject formStream)
    {
        var group = TryResolve(formStream.Get("Group"));
        if (group is not { Kind: PdfKind.Dictionary })
        {
            return false;
        }

        var subtype = TryResolve(group.Get("S"));
        return subtype is { Kind: PdfKind.Name, Text: "Transparency" };
    }

    /// <summary>
    ///     Paints a transparency-group Form XObject (<c>Do</c> on a Form with a
    ///     <c>/Group &lt;&lt; /S /Transparency &gt;&gt;</c> entry) as one object: its content is
    ///     rendered into a separate transparent layer by <see cref="RenderGroupToLayer"/>, which is
    ///     then composited onto the current surface with the constant fill opacity <c>/ca</c> and
    ///     the blend mode <c>/BM</c> in effect at the <c>Do</c> (ISO 32000-1 &#xA7;11.4, &#xA7;11.6.6),
    ///     after multiplying the layer's alpha by the active soft mask, if any.
    /// </summary>
    /// <param name="formStream">The already-resolved transparency-group Form stream object.</param>
    /// <remarks>
    ///     <para>
    ///         Approximations: every group is rendered as an <em>isolated</em> group (the layer starts
    ///         fully transparent and never sees the backdrop), which for a non-isolated group
    ///         (<c>/I false</c>) is a close approximation for Normal-blended content; a knockout
    ///         group (<c>/K true</c>) is rendered as a non-knockout group; and the group color space
    ///         <c>/CS</c> is not consulted because all blending happens in device RGB.
    ///     </para>
    ///     <para>
    ///         A group painted with a fill opacity of <c>0</c>, or lying wholly outside the surface or
    ///         the clip, paints nothing, allocates no layer, and never evaluates the active soft mask.
    ///     </para>
    /// </remarks>
    private void DrawTransparencyGroup(PdfObject formStream)
    {
        var alpha = _gs.FillAlpha;
        var mode = _gs.BlendMode;
        if (alpha <= 0f)
        {
            return;
        }

        // Decide whether the group can paint at all before touching the soft mask: a group outside
        // the surface or the clip must not render (or fail on) its mask group.
        if (!TryGetGroupRegion(formStream, out var region))
        {
            return;
        }

        var mask = ActiveSoftMask();
        var layer = RenderGroupIntoLayer(formStream, null, region);

        if (mask is not null)
        {
            ApplyGsSoftMask(mask, layer, region);
        }

        CompositeLayer(layer, _surface, region, alpha, mode);
        ReturnLayer(layer);
    }

    /// <summary>
    ///     Renders a transparency-group Form XObject into a fresh, transparent scratch layer: the
    ///     reusable group-rendering entry point shared by group painting
    ///     (<see cref="DrawTransparencyGroup"/>) and soft-mask rendering
    ///     (<see cref="ComputeSoftMask"/>).
    /// </summary>
    /// <param name="formStream">The already-resolved Form stream object to render as a group.</param>
    /// <param name="backdrop">
    ///     An optional opaque color the layer's region is filled with before the content is
    ///     rendered (for example a soft mask's backdrop color); <see langword="null"/> for a
    ///     transparent layer.
    /// </param>
    /// <param name="region">
    ///     The device pixel region of the layer that can hold rendered pixels: the clipped device
    ///     bounds of the Form's <c>/BBox</c> (the whole surface when there is no usable
    ///     <c>/BBox</c>); empty when this method returns <see langword="null"/>.
    /// </param>
    /// <returns>
    ///     The layer, rented from the layer pool at the size of the current surface, or
    ///     <see langword="null"/> when the group's region is empty (nothing to render; no layer is
    ///     allocated). The caller owns the layer and must give it back with
    ///     <see cref="ReturnLayer"/> (or dispose it); it is transparent over <paramref name="region"/>
    ///     (and rendering is confined to that region), which is all the caller may read.
    /// </returns>
    /// <remarks>
    ///     The Form's content executes under the graphics state current at the call with its
    ///     <c>/Matrix</c> concatenated, clipped to its <c>/BBox</c>, and with the constant
    ///     opacities and the blend mode reset to <c>1</c> and Normal (the group's own content is
    ///     painted with its own graphics state; the invoking state's opacity and blend mode apply
    ///     to the group as a whole instead). Content paints onto the layer by the usual operators,
    ///     so nested groups rent further layers; the nesting is bounded by
    ///     <see cref="MaxFormNestingDepth"/>. If rendering fails, the layer is disposed and the
    ///     exception propagates.
    /// </remarks>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the Form's <c>/Matrix</c> is malformed, when the nesting depth is exceeded, or
    ///     propagated from the Form's own content stream.
    /// </exception>
    private Surface? RenderGroupToLayer(PdfObject formStream, Rgba32? backdrop, out LayerRegion region)
    {
        if (!TryGetGroupRegion(formStream, out region))
        {
            return null;
        }

        return RenderGroupIntoLayer(formStream, backdrop, region);
    }

    /// <summary>
    ///     Determines the device pixel region a transparency-group Form can paint: the clipped
    ///     device bounds of its <c>/BBox</c> under <c>/Matrix</c> and the current transformation
    ///     (the whole surface when there is no usable <c>/BBox</c>), without allocating anything.
    /// </summary>
    /// <param name="formStream">The already-resolved Form stream object.</param>
    /// <param name="region">The region when this method returns <see langword="true"/>; otherwise empty.</param>
    /// <returns>
    ///     <see langword="true"/> when the region is non-empty; <see langword="false"/> when the
    ///     group's <c>/BBox</c> is degenerate or the group lies wholly outside the surface or the
    ///     clip, so it paints nothing.
    /// </returns>
    /// <exception cref="InvalidDataException">Thrown when the Form's <c>/Matrix</c> is malformed.</exception>
    private bool TryGetGroupRegion(PdfObject formStream, out LayerRegion region)
    {
        region = default;
        var matrix = ReadFormMatrix(formStream) * _gs.CurrentTransform;
        Rect bounds;
        if (TryReadFormBBox(formStream, out var bbox))
        {
            if (bbox.Width <= 0f || bbox.Height <= 0f)
            {
                return false;
            }

            bounds = TransformedBounds(bbox, matrix);
        }
        else
        {
            bounds = new Rect(0, 0, _surface.Width, _surface.Height);
        }

        var candidate = ComputeLayerRegion(bounds);
        if (candidate.IsEmpty)
        {
            return false;
        }

        region = candidate;
        return true;
    }

    /// <summary>
    ///     Rents a layer cleared over <paramref name="candidate"/> and renders the group's content into
    ///     it; the second half of <see cref="RenderGroupToLayer"/>, split out so a caller can decide
    ///     from <see cref="TryGetGroupRegion"/> whether to render before doing other work.
    /// </summary>
    /// <param name="formStream">The already-resolved Form stream object.</param>
    /// <param name="backdrop">The optional opaque color the region is filled with first.</param>
    /// <param name="candidate">The non-empty region from <see cref="TryGetGroupRegion"/>.</param>
    /// <returns>The layer; the caller owns it. On failure the layer is disposed and the exception propagates.</returns>
    private Surface RenderGroupIntoLayer(PdfObject formStream, Rgba32? backdrop, LayerRegion candidate)
    {
        var target = _surface;
        var layer = RentLayer(target.Width, target.Height, candidate);
        var rendered = false;
        try
        {
            if (backdrop is { } color)
            {
                for (var y = candidate.Top; y < candidate.Bottom; y++)
                {
                    layer.GetRowSpan(y)[candidate.Left..candidate.Right].Fill(color);
                }
            }

            _surface = layer;
            ExecuteFormContent(formStream, asGroup: true);
            rendered = true;
        }
        finally
        {
            _surface = target;
            if (!rendered)
            {
                // The layer may hold partial output: never reuse it.
                layer.Dispose();
            }
        }

        return layer;
    }

    /// <summary>
    ///     Reads a Form XObject's <c>/BBox</c> as a normalized rectangle in form space.
    /// </summary>
    /// <param name="formStream">The already-resolved Form stream object.</param>
    /// <param name="bbox">The rectangle when this method returns <see langword="true"/>.</param>
    /// <returns>
    ///     <see langword="true"/> when <c>/BBox</c> is an array of four numbers that are finite as
    ///     single-precision values (and whose extent is too); a missing or malformed entry,
    ///     including one beyond the single-precision range, is treated as absent.
    /// </returns>
    private bool TryReadFormBBox(PdfObject formStream, out Rect bbox)
    {
        bbox = default;
        var entry = TryResolve(formStream.Get("BBox"));
        if (entry is not { Kind: PdfKind.Array, Items.Count: 4 })
        {
            return false;
        }

        var values = new double[4];
        for (var i = 0; i < 4; i++)
        {
            var item = TryResolve(entry.Items[i]);
            if (item is not { Kind: PdfKind.Number } || !double.IsFinite(item.Number))
            {
                return false;
            }

            values[i] = item.Number;
        }

        var left = (float)Math.Min(values[0], values[2]);
        var bottom = (float)Math.Min(values[1], values[3]);
        var right = (float)Math.Max(values[0], values[2]);
        var top = (float)Math.Max(values[1], values[3]);

        // Narrowing can overflow a finite double to infinity, and a huge finite pair can still
        // subtract to infinity: validate the values actually used.
        var width = right - left;
        var height = top - bottom;
        if (!float.IsFinite(left) || !float.IsFinite(bottom) || !float.IsFinite(right) || !float.IsFinite(top)
            || !float.IsFinite(width) || !float.IsFinite(height))
        {
            return false;
        }

        bbox = new Rect(left, bottom, width, height);
        return true;
    }

    /// <summary>The device-space bounding box of <paramref name="rect"/> under <paramref name="matrix"/>.</summary>
    private static Rect TransformedBounds(Rect rect, Matrix3x2 matrix)
    {
        var a = Vector2.Transform(new Vector2(rect.Left, rect.Top), matrix);
        var b = Vector2.Transform(new Vector2(rect.Right, rect.Top), matrix);
        var c = Vector2.Transform(new Vector2(rect.Right, rect.Bottom), matrix);
        var d = Vector2.Transform(new Vector2(rect.Left, rect.Bottom), matrix);
        var minX = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        var maxX = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        var minY = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var maxY = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>
    ///     Starts a transparency group's own graphics state: resets the constant opacities and the
    ///     blend mode to <c>1</c> and Normal and drops the soft mask (ISO 32000-1 &#xA7;11.6.6: the
    ///     group's content is composed with its own, initial transparency parameters). The
    ///     <c>/BBox</c> clip is applied by <see cref="ClipToFormBBox"/> for every Form.
    /// </summary>
    /// <param name="groupGs">The group's starting graphics state (a clone).</param>
    private static void BeginGroupGraphicsState(GraphicsState groupGs)
    {
        groupGs.FillAlpha = 1f;
        groupGs.StrokeAlpha = 1f;
        groupGs.BlendMode = PdfBlendMode.Normal;
        groupGs.SoftMask = null;
    }

    /// <summary>
    ///     Intersects a Form XObject's starting clip with its <c>/BBox</c> (ISO 32000-1 &#xA7;8.10.1:
    ///     the bounding box is used to clip the Form's content), as a path under the Form's
    ///     <c>/Matrix</c> and the CTM at the <c>Do</c>, so a rotated or skewed Form clips to the
    ///     transformed parallelogram. Shared by every Form XObject, group or not.
    /// </summary>
    /// <param name="formStream">The already-resolved Form stream object.</param>
    /// <param name="formGs">
    ///     The Form's starting graphics state (a clone); its CTM already includes the Form's
    ///     <c>/Matrix</c>. Its <c>Clip</c> is replaced by the intersection. A missing or malformed
    ///     <c>/BBox</c> leaves the clip unchanged (lenient: no extra clip).
    /// </param>
    private void ClipToFormBBox(PdfObject formStream, GraphicsState formGs)
    {
        if (!TryReadFormBBox(formStream, out var bbox))
        {
            return;
        }

        var matrix = formGs.CurrentTransform;
        var builder = new PathBuilder();
        builder.MoveTo(Vector2.Transform(new Vector2(bbox.Left, bbox.Top), matrix));
        builder.LineTo(Vector2.Transform(new Vector2(bbox.Right, bbox.Top), matrix));
        builder.LineTo(Vector2.Transform(new Vector2(bbox.Right, bbox.Bottom), matrix));
        builder.LineTo(Vector2.Transform(new Vector2(bbox.Left, bbox.Bottom), matrix));
        builder.Close();
        var mask = ClipMask.FromPathOrNull(builder.Build(), FillRule.NonZero, _surface.Width, _surface.Height);
        formGs.Clip = ClipMask.Combine(formGs.Clip, mask);
    }
}
