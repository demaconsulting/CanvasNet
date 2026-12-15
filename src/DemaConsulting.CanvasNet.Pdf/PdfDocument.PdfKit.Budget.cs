using Kit = DemaConsulting.PdfKit;
using KitObjects = DemaConsulting.PdfKit.Objects;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The render-wide resource budget. PdfKit's limits (<see cref="Kit.PdfInterpreterOptions"/>) bound one interpreter
///     run, and a tiling cell, a soft-mask group or a Type 3 glyph procedure is a run of its own, so every interpreter
///     of a render is given the same <see cref="Kit.PdfInterpreterBudget"/> (see <see cref="Kit.PdfInterpreterOptions.SharedBudget"/>):
///     PdfKit itself counts the content, font, operation, glyph, image, shading and path-segment totals across all
///     of them and reports a spent budget as the issue or exception of a spent run limit. This file holds what PdfKit
///     does not count: the image work of inline images and stencil masks, which is pixels, not PdfKit events.
/// </summary>
public sealed partial class PdfDocument
{
    /// <summary>The default limit of <see cref="MaxImageWork"/>: 2^28 pixels or bytes, a few dozen scanned pages' worth.</summary>
    private const long DefaultMaxImageWork = 1L << 28;

    /// <summary>
    ///     The limit of image work one render may do for inline images and stencil masks (pixels declared by each draw,
    ///     bytes decoded, pixels of each stencil's painted region); exceeding it fails the render like any other
    ///     exhausted resource limit. Image XObjects are bounded by the image count. Settable so tests can lower it.
    /// </summary>
    internal long MaxImageWork { get; set; } = DefaultMaxImageWork;

    /// <summary>Gets the image work the last render did (see <see cref="MaxImageWork"/>); for tests.</summary>
    internal long LastRenderImageWork { get; private set; }

    /// <summary>
    ///     Gets what the interpreters of the last render consumed in total (PdfKit's
    ///     <see cref="Kit.PdfInterpreterBudget.Consumed"/>: content bytes and values, font bytes, operations, glyphs,
    ///     images, shadings and path segments of the page and of every nested run); for tests.
    /// </summary>
    internal Kit.PdfRunStatistics LastRenderStatistics { get; private set; }

    /// <summary>The budget shared by every interpreter of the render in progress (the page run and each nested run).</summary>
    private Kit.PdfInterpreterBudget? _kitBudget;

    /// <summary>The options of every interpreter of the render in progress: <see cref="RenderLimits"/> with the shared budget.</summary>
    private Kit.PdfInterpreterOptions? _kitRunOptions;

    /// <summary>The image work the render in progress has done so far.</summary>
    private long _imageWork;

    /// <summary>
    ///     Starts the budgets of a render: a new PdfKit budget with the totals of <see cref="RenderLimits"/>, shared by
    ///     every interpreter through <see cref="_kitRunOptions"/>, and a new image-work count.
    /// </summary>
    private void BeginRenderBudget()
    {
        _kitBudget = new Kit.PdfInterpreterBudget(RenderLimits);
        _kitRunOptions = RenderLimits with { SharedBudget = _kitBudget };
        _kitCache = new Kit.PdfInterpreterCache();
        _imageWork = 0;
        LastRenderImageWork = 0;
        LastRenderStatistics = default;
    }

    /// <summary>Ends the budgets of a render, keeping what it consumed for <see cref="LastRenderImageWork"/> and <see cref="LastRenderStatistics"/>.</summary>
    private void EndRenderBudget()
    {
        LastRenderImageWork = _imageWork;
        LastRenderStatistics = _kitBudget?.Consumed ?? default;
        _kitBudget = null;
        _kitRunOptions = null;
        _kitCache = null;
        _kitFonts.Clear();
    }

    /// <summary>
    ///     Creates an interpreter for the render in progress: it drives <paramref name="device"/>, shares the font cache
    ///     of the document and draws on the render-wide budget, so that no run can spend more than the render has left.
    /// </summary>
    /// <param name="device">The device that receives the events of the run.</param>
    private Kit.PdfContentInterpreter CreateKitInterpreter(Kit.PdfContentDevice device) =>
        new(device, _kitRunOptions, _kitCache!);

    /// <summary>
    ///     Charges image work done for one inline image or stencil: the pixels it declares each time it is drawn, the
    ///     bytes PdfKit decodes for it, and the pixels of a stencil's painted region.
    /// </summary>
    /// <param name="amount">The work, in pixels or bytes.</param>
    /// <exception cref="PdfRenderLimitException">The render has done more image work than <see cref="MaxImageWork"/> allows.</exception>
    private void ChargeImageWork(long amount)
    {
        _imageWork += amount;
        if (_imageWork > MaxImageWork)
        {
            throw new PdfRenderLimitException(
                $"[{Kit.PdfContentIssueKind.OperationLimitReached}] The render exceeded the limit of {MaxImageWork} image work units across the page and its nested content.");
        }
    }

    /// <summary>
    ///     Charges the pixels an inline image or stencil declares (<c>/Width</c> x <c>/Height</c> of its dictionary) to
    ///     the render's image work, before the image is decoded or allocated, each time it is drawn. A dictionary whose
    ///     size is missing or not a number (an indirect reference is resolved) charges nothing: the image is malformed and
    ///     skipped when it is decoded.
    /// </summary>
    /// <param name="dictionary">The image dictionary.</param>
    private void ChargeDeclaredImageWork(KitObjects.PdfDictionary dictionary)
    {
        // The entries may be indirect references; one that cannot be resolved is a malformed size, which charges nothing
        double width;
        double height;
        try
        {
            if (dictionary.Get<KitObjects.PdfNumber>("Width", _kit) is not { } w
                || dictionary.Get<KitObjects.PdfNumber>("Height", _kit) is not { } h)
            {
                return;
            }

            width = w.ToDouble();
            height = h.ToDouble();
        }
        catch (Kit.PdfException)
        {
            return;
        }

        var pixels = Math.Max(0.0, width) * Math.Max(0.0, height);
        ChargeImageWork(pixels >= long.MaxValue || double.IsNaN(pixels) ? long.MaxValue : (long)pixels);
    }
}
