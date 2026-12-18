using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>The recorded result of rendering one golden document.</summary>
/// <param name="Name">The name of the document in its corpus.</param>
/// <param name="Outcome"><c>rendered</c> when the document was drawn, <c>rejected</c> when the renderer threw an <see cref="InvalidDataException"/>.</param>
/// <param name="Pixels">The SHA-256 of the raster size and every pixel byte; empty for a rejected document.</param>
/// <param name="Counters">The work counters as <c>work:rejections:surfaces:pixels</c>; empty for a rejected document.</param>
/// <param name="Detail">The SHA-256 of the hints, the reports of what is not drawn, the position bindings, and the resolver requests; empty for a rejected document.</param>
/// <param name="Message">The rejection message; empty for a rendered document.</param>
internal sealed record GoldenRecord(string Name, string Outcome, string Pixels, string Counters, string Detail, string Message)
{
    /// <summary>The outcome of a document that was drawn.</summary>
    public const string Rendered = "rendered";

    /// <summary>The outcome of a document that the renderer rejected.</summary>
    public const string Rejected = "rejected";

    /// <summary>Writes the record as one tab-separated line.</summary>
    /// <returns>The line.</returns>
    public string ToLine() => string.Join('\t', Name, Outcome, Pixels, Counters, Detail, Escape(Message));

    /// <summary>Reads a record from a tab-separated line.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The record.</returns>
    public static GoldenRecord Parse(string line)
    {
        var parts = line.Split('\t');
        if (parts.Length != 6)
        {
            throw new FormatException($"A golden line has 6 fields, not {parts.Length}: {line}");
        }

        return new GoldenRecord(parts[0], parts[1], parts[2], parts[3], parts[4], Unescape(parts[5]));
    }

    /// <summary>Escapes a message so it fits on one line.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The escaped text.</returns>
    private static string Escape(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal);

    /// <summary>Reverses <see cref="Escape(string)"/>.</summary>
    /// <param name="text">The escaped text.</param>
    /// <returns>The text.</returns>
    private static string Unescape(string text)
    {
        var result = new StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] != '\\' || i + 1 >= text.Length)
            {
                result.Append(text[i]);
                i++;
                continue;
            }

            result.Append(text[i + 1] switch { 't' => '\t', 'n' => '\n', 'r' => '\r', var other => other });
            i += 2;
        }

        return result.ToString();
    }
}

/// <summary>Helpers shared by the golden tests: the hashes of a render and the rendering of a golden document.</summary>
internal static class GoldenSupport
{
    /// <summary>Hashes a surface: its size and every pixel byte.</summary>
    /// <param name="surface">The surface.</param>
    /// <returns>The SHA-256 as upper-case hexadecimal.</returns>
    public static string PixelHash(Surface surface)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{surface.Width}x{surface.Height}")));
        for (var y = 0; y < surface.Height; y++)
        {
            hash.AppendData(surface.GetRowSpanBytes(y));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Hashes the lines of what a render reported besides its pixels.</summary>
    /// <param name="lines">The lines, in the order the render reported them.</param>
    /// <returns>The SHA-256 as upper-case hexadecimal.</returns>
    private static string DetailHash(IEnumerable<string> lines) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));

    /// <summary>Renders a golden document through the public codec and records what came out.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The record.</returns>
    public static GoldenRecord Render(GoldenDocument document)
    {
        var hints = new List<SvgHint>();
        var reports = new List<SvgUnsupportedFeature>();
        var bindings = new List<SvgPositionBinding>();
        var resolver = document.UseResolver ? new GoldenImageResolver() : null;
        var work = new SvgRenderSupport.RenderDiagnostics();
        var options = new SvgLoadOptions
        {
            UseSystemFonts = false,
            HintHandler = hints.Add,
            ImageResolver = resolver,
            UnsupportedFeatureHandler = reports.Add,
            BindingHandler = bindings.Add
        };

        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(document.Svg));
            using var surface = SvgCodec.LoadWithDiagnostics(stream, document.Width, document.Height, options, work);
            var detail = hints.Select(h => $"hint|{h.Code}|{h.Count}|{h.Message}")
                .Concat(reports.Select(r => $"report|{r.Code}|{r.Count}|{r.Message}"))
                .Concat(bindings.Select(b => string.Create(
                    CultureInfo.InvariantCulture,
                    $"binding|{b.Element}|{b.ElementId}|{b.ElementIndex}|{b.Attribute}|{b.Value}|{b.ImageId}|{b.Selector}|{b.XAttribute}|{b.YAttribute}|{b.X}|{b.Y}|{b.Code}|{b.Message}")))
                .Concat((resolver?.Requests ?? []).Select(r => $"request|{r}"));
            var counters = string.Create(CultureInfo.InvariantCulture, $"{work.WorkCharged}:{work.BudgetRejections}:{work.EffectSurfacesAllocated}:{work.EffectPixelsAllocated}");
            return new GoldenRecord(document.Name, GoldenRecord.Rendered, PixelHash(surface), counters, DetailHash(detail), string.Empty);
        }
        catch (InvalidDataException ex)
        {
            return new GoldenRecord(document.Name, GoldenRecord.Rejected, string.Empty, string.Empty, string.Empty, ex.Message);
        }
    }
}
