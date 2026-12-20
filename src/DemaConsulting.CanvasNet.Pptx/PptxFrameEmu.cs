namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     An axis-aligned rectangle in slide coordinates, in EMU (English Metric Units; 914400 EMU per inch), with
///     the origin at the top-left corner of the slide - the same unit as <see cref="PptxSlideSize"/>.
/// </summary>
/// <remarks>
///     For a rotated or flipped element, or one inside a transformed group, this is the bounding box of the
///     element's frame after every transform is applied.
/// </remarks>
/// <param name="X">The left edge, in EMU.</param>
/// <param name="Y">The top edge, in EMU.</param>
/// <param name="Width">The width, in EMU.</param>
/// <param name="Height">The height, in EMU.</param>
public readonly record struct PptxFrameEmu(long X, long Y, long Width, long Height);
