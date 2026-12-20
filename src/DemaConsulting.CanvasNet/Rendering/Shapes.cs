using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Rendering;

/// <summary>
///     Convenience shape-drawing extension methods on <see cref="DrawingContext"/>, each building a
///     <see cref="Path"/> via the corresponding <see cref="Path.Rectangle"/>/
///     <see cref="Path.RoundRectangle"/>/<see cref="Path.Circle"/> factory and forwarding to
///     <see cref="DrawingContext.FillPath(Path, Rgba32, FillRule)"/> or
///     <see cref="DrawingContext.StrokePath(Path, StrokeStyle, Rgba32)"/>.
/// </summary>
public static class Shapes
{
    /// <summary>Fills an axis-aligned rectangle on <paramref name="context"/>.</summary>
    public static void FillRect(this DrawingContext context, float x, float y, float width, float height, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.FillPath(Path.Rectangle(x, y, width, height), color);
    }

    /// <summary>Strokes an axis-aligned rectangle on <paramref name="context"/>.</summary>
    public static void StrokeRect(this DrawingContext context, float x, float y, float width, float height, StrokeStyle style, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.StrokePath(Path.Rectangle(x, y, width, height), style, color);
    }

    /// <summary>Fills a rounded rectangle on <paramref name="context"/>.</summary>
    public static void FillRoundRect(this DrawingContext context, float x, float y, float width, float height, float radius, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.FillPath(Path.RoundRectangle(x, y, width, height, radius), color);
    }

    /// <summary>Strokes a rounded rectangle on <paramref name="context"/>.</summary>
    public static void StrokeRoundRect(this DrawingContext context, float x, float y, float width, float height, float radius, StrokeStyle style, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.StrokePath(Path.RoundRectangle(x, y, width, height, radius), style, color);
    }

    /// <summary>Fills a circle on <paramref name="context"/>.</summary>
    public static void FillCircle(this DrawingContext context, float centerX, float centerY, float radius, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.FillPath(Path.Circle(centerX, centerY, radius), color);
    }

    /// <summary>Strokes a circle on <paramref name="context"/>.</summary>
    public static void StrokeCircle(this DrawingContext context, float centerX, float centerY, float radius, StrokeStyle style, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.StrokePath(Path.Circle(centerX, centerY, radius), style, color);
    }
}
