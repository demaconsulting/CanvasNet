using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Charts.OpenXml;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     Implements the <see cref="PptxDocument"/> element-containment policy: which failures are
///     about a single shape-tree element (and so skip just that element), how a skipped element is
///     described for <see cref="PptxRenderOptions.OnElementSkipped"/>, and how resource-limit
///     failures are kept out of containment.
/// </summary>
/// <remarks>
///     Atomicity is achieved by ordering, not by a scratch surface: every <c>Prepare*</c> method in
///     <c>PptxDocument.Render.cs</c> resolves everything that can fail (geometry, fills, colors,
///     images, text layout) into locals and returns an action that only composites those resolved
///     values onto the surface. <c>RenderNode</c> catches containable exceptions around the resolve
///     step alone, so a contained element has touched no pixel, and a failure inside the paint
///     action - which never throws for a resolved element - is never mistaken for a skippable one.
///     A scratch layer would cost a full-surface allocation and composite per element and could not
///     remove the need to resolve first.
/// </remarks>
public sealed partial class PptxDocument
{
    /// <summary>
    ///     The <see cref="Exception.Data"/> key that marks an <see cref="InvalidDataException"/> as a
    ///     resource-limit failure (see <see cref="CreateLimitException"/>), which element
    ///     containment must never absorb.
    /// </summary>
    private const string ResourceLimitDataKey = "DemaConsulting.CanvasNet.Pptx.ResourceLimit";

    /// <summary>
    ///     The <see cref="PptxSkippedElement.Feature"/> code for malformed data.
    /// </summary>
    internal const string InvalidDataFeatureCode = "pptx-invalid-data";

    /// <summary>
    ///     Creates the <see cref="InvalidDataException"/> thrown when a resource limit is exceeded
    ///     (the group nesting depth, the render-wide SVG picture budget). The public exception type is
    ///     unchanged; the exception is only marked so that <see cref="IsContainable"/> refuses it.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The marked exception.</returns>
    private static InvalidDataException CreateLimitException(string message)
    {
        var exception = new InvalidDataException(message);
        exception.Data[ResourceLimitDataKey] = true;
        return exception;
    }

    /// <summary>
    ///     Determines whether a failure while resolving one shape-tree element may be contained -
    ///     the element skipped and the rest of the slide drawn. An allow-list, not a catch-all:
    ///     <list type="bullet">
    ///         <item><description><see cref="PptxUnsupportedFeatureException"/>: a feature this package does not implement.</description></item>
    ///         <item><description><see cref="InvalidDataException"/>: malformed element data, except a resource-limit failure (<see cref="CreateLimitException"/>).</description></item>
    ///         <item><description><see cref="UnsupportedImageFeatureException"/>, <see cref="ChartUnsupportedFeatureException"/>, and <see cref="EndOfStreamException"/>: a codec or chart reader refusing or running out of data.</description></item>
    ///     </list>
    ///     Cancellation (<see cref="OperationCanceledException"/>), other resource limits (for
    ///     example <c>ImageSourceBudgetException</c>), <see cref="OutOfMemoryException"/>, and
    ///     programming errors (<see cref="ArgumentException"/>, <see cref="NullReferenceException"/>,
    ///     <see cref="InvalidOperationException"/>) are never contained.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns><see langword="true"/> when the element may be skipped.</returns>
    internal static bool IsContainable(Exception exception) =>
        exception switch
        {
            PptxUnsupportedFeatureException or UnsupportedImageFeatureException or ChartUnsupportedFeatureException or EndOfStreamException => true,
            InvalidDataException => !exception.Data.Contains(ResourceLimitDataKey),
            _ => false,
        };

    /// <summary>
    ///     Resolves the stable <see cref="PptxSkippedElement.Feature"/> code for a contained exception.
    /// </summary>
    /// <param name="exception">A containable exception (or an SVG-fallback note).</param>
    /// <returns>The feature code.</returns>
    internal static string ResolveFeatureCode(Exception exception) =>
        exception switch
        {
            PptxUnsupportedFeatureException { Feature.Length: > 0 } unsupported => unsupported.Feature,
            PptxUnsupportedFeatureException => "pptx-unsupported-feature",
            UnsupportedImageFeatureException => "pptx-image-feature",
            ChartUnsupportedFeatureException => "pptx-chart-feature",
            _ => InvalidDataFeatureCode,
        };

    /// <summary>
    ///     Determines whether an element is a placeholder shape, whose master/layout copy is never drawn.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> when the element has a <c>&lt;p:ph&gt;</c>.</returns>
    private static bool IsPlaceholderElement(XElement element) =>
        element.Elements().Any(nv => nv.Name.LocalName.StartsWith("nv", StringComparison.Ordinal) &&
            nv.Element(PresentationNamespace + "nvPr")?.Element(PresentationNamespace + "ph") is not null);

    /// <summary>
    ///     Reports one skipped element (or SVG-fallback note) to
    ///     <see cref="PptxRenderOptions.OnElementSkipped"/>; does nothing when no callback is set.
    /// </summary>
    /// <param name="element">The element's raw XML.</param>
    /// <param name="kind">The kind of element.</param>
    /// <param name="exception">The exception (or note) that describes it.</param>
    /// <param name="context">The render context of the shape tree being walked.</param>
    /// <param name="parentToSurface">The transform from the element's parent space to surface pixels.</param>
    /// <param name="options">The render options.</param>
    private static void ReportSkippedElement(
        XElement element,
        PptxElementKind kind,
        Exception exception,
        NodeRenderContext context,
        Matrix3x2 parentToSurface,
        PptxRenderOptions? options)
    {
        if (options?.OnElementSkipped is not { } callback)
        {
            return;
        }

        var (id, name) = ResolveElementIdentity(element);
        var frame = TryResolveSlideFrame(element, parentToSurface * context.SurfaceToSlideEmu);
        callback(new PptxSkippedElement(
            context.SlideIndex, id, name, kind, frame, context.Source, exception, ResolveFeatureCode(exception)));
    }

    /// <summary>
    ///     Reads an element's <c>id</c> and <c>name</c> from its <c>cNvPr</c> (found under its
    ///     <c>nv*Pr</c> child), without failing on malformed values.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The id and name, each <see langword="null"/> when unknown.</returns>
    private static (int? Id, string? Name) ResolveElementIdentity(XElement element)
    {
        var cNvPr = element.Elements()
            .Where(nv => nv.Name.LocalName.StartsWith("nv", StringComparison.Ordinal))
            .Select(nv => nv.Elements().FirstOrDefault(e => e.Name.LocalName == "cNvPr"))
            .FirstOrDefault(e => e is not null);
        if (cNvPr is null)
        {
            return (null, null);
        }

        var idText = (string?)cNvPr.Attribute("id");
        int? id = int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        return (id, (string?)cNvPr.Attribute("name"));
    }

    /// <summary>
    ///     Best-effort frame of an element in slide coordinates (the bounding box of its transformed
    ///     frame), or <see langword="null"/> when it has no readable frame.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="parentToSlideEmu">The transform from the element's parent space to slide EMU.</param>
    /// <returns>The frame, or <see langword="null"/>.</returns>
    private static PptxFrameEmu? TryResolveSlideFrame(XElement element, Matrix3x2 parentToSlideEmu)
    {
        var xfrm = element.Element(PresentationNamespace + "xfrm") ??
            element.Element(PresentationNamespace + "spPr")?.Element(DrawingNamespace + "xfrm") ??
            element.Element(PresentationNamespace + "grpSpPr")?.Element(DrawingNamespace + "xfrm");
        if (xfrm is null)
        {
            return null;
        }

        try
        {
            var frame = ResolveShapeFrame(xfrm);
            var toSlide = frame.Transform * parentToSlideEmu;
            var corners = new[]
            {
                Vector2.Transform(new Vector2(0, 0), toSlide),
                Vector2.Transform(new Vector2(frame.WidthEmu, 0), toSlide),
                Vector2.Transform(new Vector2(0, frame.HeightEmu), toSlide),
                Vector2.Transform(new Vector2(frame.WidthEmu, frame.HeightEmu), toSlide),
            };
            var minX = corners.Min(c => c.X);
            var minY = corners.Min(c => c.Y);
            var maxX = corners.Max(c => c.X);
            var maxY = corners.Max(c => c.Y);
            if (!float.IsFinite(minX) || !float.IsFinite(minY) || !float.IsFinite(maxX) || !float.IsFinite(maxY))
            {
                return null;
            }

            return new PptxFrameEmu(
                (long)Math.Round(minX), (long)Math.Round(minY), (long)Math.Round(maxX - minX), (long)Math.Round(maxY - minY));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
