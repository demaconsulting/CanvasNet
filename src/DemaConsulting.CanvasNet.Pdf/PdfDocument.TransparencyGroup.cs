using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Renders a transparency-group Form XObject into a fresh, transparent scratch layer: the
    ///     reusable group-rendering entry point of soft-mask rendering (<see cref="ComputeSoftMask"/>).
    ///     (A group painted by <c>Do</c> is rendered by the PdfKit adapter's scope handling, see
    ///     <c>PdfDocument.PdfKit.Device.cs</c>'s <c>BeginKitGroup</c>.)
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
            ExecuteFormContent(formStream);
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
}
