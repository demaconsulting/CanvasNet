using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>The verdict of the dual-path comparison of one document.</summary>
internal enum ParityStatus
{
    /// <summary>Fully ported, and both paths produced exactly the same pixels, hints, and diagnostics.</summary>
    Identical,

    /// <summary>Fully ported, and both paths rejected the document with an <see cref="InvalidDataException"/>.</summary>
    BothRejected,

    /// <summary>Not fully ported: the document uses a feature the model renderer does not draw yet, so it is not compared.</summary>
    NotPorted,

    /// <summary>
    ///     Not comparable by design: every finding is a difference of meaning the model keeps on purpose (see
    ///     <c>SvgModelFeatures.ByDesign</c>), so the two paths are not expected to agree and the document is not compared.
    /// </summary>
    ByDesign,

    /// <summary>
    ///     The document has a difference of meaning the model keeps on purpose, but the elements that own it could be
    ///     removed from the document and the remainder, rendered by both paths, is at exact parity.
    /// </summary>
    MaskedIdentical,

    /// <summary>
    ///     The document has a difference of meaning the model keeps on purpose; with the elements that own it removed,
    ///     both paths reject the remainder alike.
    /// </summary>
    MaskedBothRejected,

    /// <summary>Fully ported, but the pixels, the hints, or the diagnostics differ.</summary>
    Mismatch,

    /// <summary>Fully ported, but one path rendered the document and the other rejected it.</summary>
    OutcomeMismatch
}

/// <summary>The result of comparing one document through both render paths.</summary>
/// <param name="Name">The name of the document in its corpus.</param>
/// <param name="Status">The verdict.</param>
/// <param name="Features">The features that keep the document from being fully ported; empty when it is.</param>
/// <param name="Detail">What differed, or an empty string.</param>
internal sealed record ParityResult(string Name, ParityStatus Status, IReadOnlyList<string> Features, string Detail);

/// <summary>
///     The dual-path parity harness: renders a document through <c>SvgCodec</c> (the XML tree) and through the reader,
///     the typed model, and <c>SvgModelRenderer</c>, and compares the outcomes exactly.
/// </summary>
/// <remarks>
///     A document is compared only when <c>SvgModelFeatures</c> finds nothing it does not draw yet. Pixels are compared
///     byte for byte; there is no tolerance. The arrowhead hints reported through the hint handler, the work counters
///     of the effects pipeline, and the requests made to the image resolver (when a document asks for one) are compared as
///     well. Two rejections count as agreement when both are an
///     <see cref="InvalidDataException"/> and have the same deterministic limit message (a magnitude, depth, cycle, or
///     budget error); the messages of a free-form fault differ by design, because the reader and the renderer name the
///     fault in their own words, but a limit error on one path against a fault on the other is a mismatch.
/// </remarks>
internal static class SvgParityHarness
{
    /// <summary>The raster width used when a document does not ask for another.</summary>
    public const int DefaultWidth = 128;

    /// <summary>The raster height used when a document does not ask for another.</summary>
    public const int DefaultHeight = 96;

    /// <summary>Compares one document given as text.</summary>
    /// <param name="name">The name of the document, for reports.</param>
    /// <param name="svg">The document text.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="height">The raster height.</param>
    /// <param name="useResolver">Whether both paths get a <see cref="ParityImageResolver"/>, whose requests are compared too.</param>
    /// <returns>The result.</returns>
    public static ParityResult Compare(string name, string svg, int width = DefaultWidth, int height = DefaultHeight, bool useResolver = false) =>
        Compare(name, svg, width, height, useResolver, allowMasking: true);

    /// <summary>Compares one document given as text, optionally comparing the rest of a document that is not comparable as a whole.</summary>
    /// <param name="name">The name of the document, for reports.</param>
    /// <param name="svg">The document text.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="height">The raster height.</param>
    /// <param name="useResolver">Whether both paths get a <see cref="ParityImageResolver"/>, whose requests are compared too.</param>
    /// <param name="allowMasking">
    ///     Whether a document whose findings are all differences of meaning is compared with the elements that own them
    ///     removed from both paths, so that a local difference cannot hide a mismatch elsewhere in the document.
    /// </param>
    /// <returns>The result.</returns>
    private static ParityResult Compare(string name, string svg, int width, int height, bool useResolver, bool allowMasking)
    {
        // Load the model first: its findings decide whether the document is compared at all
        SvgDocument? document = null;
        string? loadError = null;
        try
        {
            document = SvgReader.Read(svg);
        }
        catch (InvalidDataException ex)
        {
            loadError = ex.Message;
        }

        IReadOnlyList<string> features = document is null ? Array.Empty<string>() : SvgModelFeatures.FindPending(document);
        if (features.Count > 0)
        {
            var byDesign = features.All(f => SvgModelFeatures.ByDesign.Contains(f));
            if (byDesign && allowMasking && document is not null && Mask(svg, document) is { } masked)
            {
                // The difference is local: compare everything else, exactly
                var rest = Compare(name, masked.Text, width, height, useResolver, allowMasking: false);
                return rest.Status switch
                {
                    ParityStatus.Identical => new ParityResult(name, ParityStatus.MaskedIdentical, features, $"{masked.Removed} element(s) removed"),
                    ParityStatus.BothRejected => new ParityResult(name, ParityStatus.MaskedBothRejected, features, rest.Detail),
                    _ => new ParityResult(name, rest.Status, rest.Features, $"after removing {masked.Removed} element(s) that own a difference of meaning: {rest.Detail}")
                };
            }

            return new ParityResult(name, byDesign ? ParityStatus.ByDesign : ParityStatus.NotPorted, features, string.Empty);
        }

        // Render through the element path with hint capture and diagnostics
        var legacyHints = new List<SvgHint>();
        var legacyUnsupported = new List<SvgUnsupportedFeature>();
        var legacyBindings = new List<SvgPositionBinding>();
        var legacyDiagnostics = new SvgCodec.RenderDiagnostics();
        var legacyResolver = useResolver ? new ParityImageResolver() : null;
        var (legacy, legacyError) = Try(() =>
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
            return SvgCodec.LoadWithElementWalkerForParityTests(
                stream,
                width,
                height,
                new SvgLoadOptions { UseSystemFonts = false, HintHandler = legacyHints.Add, ImageResolver = legacyResolver, UnsupportedFeatureHandler = legacyUnsupported.Add, BindingHandler = legacyBindings.Add },
                legacyDiagnostics);
        });

        // Render through the model path; a document the reader rejects counts as a model rejection
        var modelHints = new List<SvgHint>();
        var modelUnsupported = new List<SvgUnsupportedFeature>();
        var modelBindings = new List<SvgPositionBinding>();
        var modelDiagnostics = new SvgCodec.RenderDiagnostics();
        var modelResolver = useResolver ? new ParityImageResolver() : null;
        Surface? model = null;
        string? modelError = loadError;
        if (document is not null)
        {
            (model, modelError) = Try(() => SvgModelRenderer.Render(
                document,
                width,
                height,
                new SvgLoadOptions { UseSystemFonts = false, HintHandler = modelHints.Add, ImageResolver = modelResolver, UnsupportedFeatureHandler = modelUnsupported.Add, BindingHandler = modelBindings.Add },
                modelDiagnostics));
        }

        using (legacy)
        using (model)
        {
            var verdict = Judge(name, legacy, legacyError, model, modelError, legacyHints, modelHints, legacyDiagnostics, modelDiagnostics);

            // The features reported as not drawn and the position bindings are part of the observable result
            if (verdict.Status == ParityStatus.Identical)
            {
                if (!legacyUnsupported.Select(Describe).SequenceEqual(modelUnsupported.Select(Describe)))
                {
                    return new ParityResult(name, ParityStatus.Mismatch, [], "the unsupported-feature reports differ: " +
                        $"[{string.Join("; ", legacyUnsupported.Select(Describe))}] against [{string.Join("; ", modelUnsupported.Select(Describe))}]");
                }

                if (!legacyBindings.SequenceEqual(modelBindings))
                {
                    return new ParityResult(name, ParityStatus.Mismatch, [], "the position-binding reports differ");
                }
            }

            // What each path asked the host for is part of the observable result
            if (verdict.Status == ParityStatus.Identical && legacyResolver is not null && modelResolver is not null &&
                !legacyResolver.Requests.SequenceEqual(modelResolver.Requests))
            {
                return new ParityResult(name, ParityStatus.Mismatch, [], "the resolver requests differ: " +
                    $"[{string.Join("; ", legacyResolver.Requests)}] against [{string.Join("; ", modelResolver.Requests)}]");
            }

            return verdict;
        }
    }

    /// <summary>The most elements of a document that the masking will try to remove one by one.</summary>
    private const int MaxMaskedElements = 600;

    /// <summary>
    ///     Removes the elements that own a difference of meaning from a document, so the rest can be compared.
    /// </summary>
    /// <remarks>
    ///     Elements are tried children first (reverse document order); an element is removed when removing it lowers the
    ///     number of places that contribute a finding (<c>SvgModelFeatures.CountOccurrences</c>), so the deepest owner of a
    ///     finding goes and its unaffected siblings, parents, and the rest of the document stay. The result is used only
    ///     when the remainder has no finding left.
    /// </remarks>
    /// <param name="svg">The document text.</param>
    /// <param name="document">The model of the document.</param>
    /// <returns>The remaining text and the number of removed elements, or <see langword="null"/> when the findings are not local to removable elements.</returns>
    private static (string Text, int Removed)? Mask(string svg, SvgDocument document)
    {
        System.Xml.Linq.XDocument xml;
        try
        {
            xml = System.Xml.Linq.XDocument.Parse(svg, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }

        if (xml.Root is null)
        {
            return null;
        }

        var elements = xml.Root.Descendants().ToList();
        if (elements.Count > MaxMaskedElements)
        {
            return null;
        }

        var current = SvgModelFeatures.CountOccurrences(document);
        var removed = 0;
        for (var i = elements.Count - 1; i >= 0 && current > 0; i--)
        {
            var element = elements[i];
            var parent = element.Parent!;
            var previous = element.PreviousNode;
            element.Remove();
            var count = CountAfterRemoval(xml);
            if (count is { } lower && lower < current)
            {
                current = lower;
                removed++;
                continue;
            }

            // Put it back where it was
            if (previous is null)
            {
                parent.AddFirst(element);
            }
            else
            {
                previous.AddAfterSelf(element);
            }
        }

        return current == 0 && removed > 0 ? (xml.ToString(System.Xml.Linq.SaveOptions.DisableFormatting), removed) : null;
    }

    /// <summary>Counts the findings of a candidate document.</summary>
    /// <param name="xml">The candidate.</param>
    /// <returns>The count, or <see langword="null"/> when the reader rejects the candidate.</returns>
    private static int? CountAfterRemoval(System.Xml.Linq.XDocument xml)
    {
        try
        {
            return SvgModelFeatures.CountOccurrences(SvgReader.Read(xml.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Writes an unsupported-feature report as one comparable line.</summary>
    /// <param name="feature">The report.</param>
    /// <returns>The code, the count, and the message.</returns>
    private static string Describe(SvgUnsupportedFeature feature) => $"{feature.Code}|{feature.Count}|{feature.Message}";

    /// <summary>The fragments that mark a rejection message as a deterministic limit or cycle error, never a free-form fault.</summary>
    private static readonly string[] LimitMarkers =
    [
        "Exceeded the maximum",
        "exceeds the maximum",
        "exceeds the supported depth",
        "resolves to too",
        "contains a cycle",
        "commands and points",
        "nested deeper than",
        "is longer than",
        "contains more than",
        "is larger than",
        "must not exceed",
        "must be between"
    ];

    /// <summary>Gets the identity of a rejection for comparison: the message of a limit error, or none for a free-form fault.</summary>
    /// <param name="message">The rejection message, or <see langword="null"/>.</param>
    /// <returns>The message when it is a deterministic limit error; otherwise <see langword="null"/>.</returns>
    internal static string? LimitKey(string? message) =>
        message is not null && LimitMarkers.Any(marker => message.Contains(marker, StringComparison.Ordinal))
            ? System.Text.RegularExpressions.Regex.Replace(message, "\u0027[^\u0027]*\u0027", "\u0027?\u0027")
            : null;

    /// <summary>Compares the outcomes of the two paths.</summary>
    /// <param name="name">The document name.</param>
    /// <param name="legacy">The element path's surface, or <see langword="null"/> when it rejected the document.</param>
    /// <param name="legacyError">The element path's rejection, or <see langword="null"/>.</param>
    /// <param name="model">The model path's surface, or <see langword="null"/> when it rejected the document.</param>
    /// <param name="modelError">The model path's rejection, or <see langword="null"/>.</param>
    /// <param name="legacyHints">The hints the element path reported.</param>
    /// <param name="modelHints">The hints the model path reported.</param>
    /// <param name="legacyDiagnostics">The work counters of the element path.</param>
    /// <param name="modelDiagnostics">The work counters of the model path.</param>
    /// <returns>The verdict.</returns>
    internal static ParityResult Judge(
        string name,
        Surface? legacy,
        string? legacyError,
        Surface? model,
        string? modelError,
        List<SvgHint> legacyHints,
        List<SvgHint> modelHints,
        SvgCodec.RenderDiagnostics legacyDiagnostics,
        SvgCodec.RenderDiagnostics modelDiagnostics)
    {
        if (legacy is null && model is null)
        {
            // A deterministic limit rejection must be the same on both paths; a free-form fault message is exempt
            var legacyLimit = LimitKey(legacyError);
            var modelLimit = LimitKey(modelError);
            if (!string.Equals(legacyLimit, modelLimit, StringComparison.Ordinal))
            {
                return new ParityResult(
                    name,
                    ParityStatus.Mismatch,
                    [],
                    $"both paths rejected the document for different reasons: element path: {legacyError}; model path: {modelError}");
            }

            return new ParityResult(name, ParityStatus.BothRejected, [], $"element path: {legacyError}; model path: {modelError}");
        }

        if (legacy is null || model is null)
        {
            var detail = legacy is null
                ? $"only the element path rejected the document: {legacyError}"
                : $"only the model path rejected the document: {modelError}";
            return new ParityResult(name, ParityStatus.OutcomeMismatch, [], detail);
        }

        var difference = FirstDifference(legacy, model);
        if (difference is not null)
        {
            return new ParityResult(name, ParityStatus.Mismatch, [], difference);
        }

        // The hints and the effects work counters are part of the observable result
        if (!legacyHints.SequenceEqual(modelHints))
        {
            return new ParityResult(name, ParityStatus.Mismatch, [], "the hints differ");
        }

        if (legacyDiagnostics.WorkCharged != modelDiagnostics.WorkCharged ||
            legacyDiagnostics.BudgetRejections != modelDiagnostics.BudgetRejections ||
            legacyDiagnostics.EffectSurfacesAllocated != modelDiagnostics.EffectSurfacesAllocated ||
            legacyDiagnostics.EffectPixelsAllocated != modelDiagnostics.EffectPixelsAllocated)
        {
            return new ParityResult(name, ParityStatus.Mismatch, [], "the work counters differ");
        }

        return new ParityResult(name, ParityStatus.Identical, [], string.Empty);
    }

    /// <summary>Finds the first pixel at which two surfaces differ.</summary>
    /// <param name="a">The first surface.</param>
    /// <param name="b">The second surface.</param>
    /// <returns>A description of the difference and the number of differing pixels, or <see langword="null"/> when identical.</returns>
    private static string? FirstDifference(Surface a, Surface b)
    {
        if (a.Width != b.Width || a.Height != b.Height)
        {
            return $"the sizes differ: {a.Width}x{a.Height} against {b.Width}x{b.Height}";
        }

        var count = 0;
        string? first = null;
        for (var y = 0; y < a.Height; y++)
        {
            var left = a.GetRowSpan(y);
            var right = b.GetRowSpan(y);
            for (var x = 0; x < left.Length; x++)
            {
                if (left[x].Equals(right[x]))
                {
                    continue;
                }

                count++;
                first ??= $"pixel ({x},{y}): {left[x]} against {right[x]}";
            }
        }

        return count == 0 ? null : $"{count} pixels differ, first at {first}";
    }

    /// <summary>Runs a render, turning an <see cref="InvalidDataException"/> into a rejection.</summary>
    /// <param name="render">The render.</param>
    /// <returns>The surface, or the rejection message.</returns>
    private static (Surface? Surface, string? Error) Try(Func<Surface> render)
    {
        try
        {
            return (render(), null);
        }
        catch (InvalidDataException ex)
        {
            return (null, ex.Message);
        }
    }
}
