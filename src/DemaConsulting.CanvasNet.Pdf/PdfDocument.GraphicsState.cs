using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The paint parameters of the graphics state the rasterizer reads while painting: PdfKit's content
    ///     interpreter owns the real graphics state (operators, <c>q</c>/<c>Q</c> stack, text state), and the
    ///     adapter copies the values the rasterizer needs into this record at each paint event (see
    ///     <c>PdfDocument.PdfKit.Device.cs</c>'s <c>KitSyncState</c>).
    /// </summary>
    /// <remarks>
    ///     Every field's initial value is the PDF specification's own documented default for a freshly started
    ///     content stream, <em>not</em> necessarily the corresponding <see cref="Drawing.StrokeStyle"/>
    ///     constructor default (most notably <see cref="MiterLimit"/>: the PDF default is <c>10</c>, while
    ///     <see cref="Drawing.StrokeStyle"/>'s own C# default is <c>4</c>) - every
    ///     <see cref="Drawing.StrokeStyle"/> constructed while painting a stroke must pass every one of these
    ///     fields explicitly.
    /// </remarks>
    private sealed class GraphicsState
    {
        /// <summary>
        ///     Gets or sets the current transformation matrix, mapping PDF user-space points to device
        ///     pixel-space points.
        /// </summary>
        internal Matrix3x2 CurrentTransform { get; set; }

        /// <summary>Gets or sets the line width, in user-space units (not yet scaled by the CTM). The PDF default is <c>1</c>.</summary>
        internal float LineWidth { get; set; } = 1f;

        /// <summary>Gets or sets the line cap style. The PDF default is <see cref="Drawing.LineCap.Butt"/>.</summary>
        internal LineCap LineCap { get; set; } = LineCap.Butt;

        /// <summary>Gets or sets the line join style. The PDF default is <see cref="Drawing.LineJoin.Miter"/>.</summary>
        internal LineJoin LineJoin { get; set; } = LineJoin.Miter;

        /// <summary>Gets or sets the miter limit. The PDF default is <c>10</c>.</summary>
        internal float MiterLimit { get; set; } = 10f;

        /// <summary>Gets or sets the dash pattern's on/off lengths in user-space units, or <see langword="null"/> for a solid stroke.</summary>
        internal IReadOnlyList<float>? DashArray { get; set; }

        /// <summary>Gets or sets the dash pattern's phase, in user-space units.</summary>
        internal float DashPhase { get; set; }

        /// <summary>Gets or sets the current fill color. The PDF default is opaque black.</summary>
        internal Rgba32 FillColor { get; set; } = new(0, 0, 0, 255);

        /// <summary>Gets or sets the current stroke color. The PDF default is opaque black.</summary>
        internal Rgba32 StrokeColor { get; set; } = new(0, 0, 0, 255);

        /// <summary>Gets or sets the constant fill opacity (<c>/ca</c>), in the range <c>0</c> to <c>1</c>.</summary>
        internal float FillAlpha { get; set; } = 1f;

        /// <summary>Gets or sets the constant stroke opacity (<c>/CA</c>), in the range <c>0</c> to <c>1</c>.</summary>
        internal float StrokeAlpha { get; set; } = 1f;

        /// <summary>Gets or sets the current blend mode (<c>/BM</c>).</summary>
        internal PdfBlendMode BlendMode { get; set; } = PdfBlendMode.Normal;

        /// <summary>Gets or sets the current soft mask (<c>/SMask</c>), or <see langword="null"/> for none.</summary>
        internal SoftMask? SoftMask { get; set; }

        /// <summary>Gets or sets the current fill color space. The PDF default is <c>DeviceGray</c>.</summary>
        internal PdfColorSpace FillColorSpace { get; set; } = PdfColorSpace.DeviceGray;

        /// <summary>Gets or sets the current stroke color space. The PDF default is <c>DeviceGray</c>.</summary>
        internal PdfColorSpace StrokeColorSpace { get; set; } = PdfColorSpace.DeviceGray;

        /// <summary>Gets or sets the selected fill pattern, or <see langword="null"/> when the fill color space is not a pattern space.</summary>
        internal ResolvedPattern? FillPattern { get; set; }

        /// <summary>Gets or sets the selected stroke pattern, or <see langword="null"/> when the stroke color space is not a pattern space.</summary>
        internal ResolvedPattern? StrokePattern { get; set; }

        /// <summary>
        ///     Gets or sets a value indicating whether the fill color could be resolved. <see langword="false"/> when its
        ///     color space could not be read and has no device space to stand in for it: filling then paints nothing.
        /// </summary>
        internal bool FillPaintable { get; set; } = true;

        /// <summary>Gets or sets a value indicating whether the stroke color could be resolved; see <see cref="FillPaintable"/>.</summary>
        internal bool StrokePaintable { get; set; } = true;

        /// <summary>Gets or sets the text-rendering mode (<c>0</c> fill, <c>1</c> stroke, <c>2</c> both, <c>3</c> invisible, <c>4</c>-<c>7</c> with clip).</summary>
        internal int RenderMode { get; set; }

        /// <summary>
        ///     Gets or sets the current clipping path's antialiased coverage mask, or <see langword="null"/>
        ///     when no clipping path has been set (the entire output device). A newly computed clip is always
        ///     combined with this field's previous value via <see cref="ClipMask.Combine"/>.
        /// </summary>
        internal ClipMask? Clip { get; set; }
    }

    /// <summary>The currently active paint state of the render in progress.</summary>
    private GraphicsState _gs = null!;
}
