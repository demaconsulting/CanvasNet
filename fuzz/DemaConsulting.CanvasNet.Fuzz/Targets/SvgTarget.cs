using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;

namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     Fuzz target for <c>DemaConsulting.CanvasNet.Svg</c>: parses an SVG document and renders it at a small fixed size.
/// </summary>
/// <remarks>
///     <para>
///         The budgets of <see cref="SvgReadOptions"/> are set far below their defaults, so that an execution stays
///         cheap and a runaway document is a clean limit error instead of a stalled machine. Installed fonts are not
///         used (the run is the same on every machine). The <c>image</c> elements may name files, so the target
///         gives the renderer a <see cref="FolderImageResolver"/> whose file-access policy denies every file: the
///         resolver code runs and the harness never reads a file.
///     </para>
///     <para>
///         Handled by design: <see cref="InvalidDataException"/> (a malformed document, or a read budget that the
///         document exceeds). Everything else is a defect.
///     </para>
/// </remarks>
internal static class SvgTarget
{
    /// <summary>The width and height, in pixels, of the rendered surface.</summary>
    internal const int Size = 128;

    /// <summary>
    ///     Parses and renders one input.
    /// </summary>
    /// <param name="data">The bytes of the input.</param>
    internal static void Run(ReadOnlySpan<byte> data)
    {
        var options = new SvgLoadOptions
        {
            UseSystemFonts = false,
            ReadOptions = new SvgReadOptions
            {
                MaxDocumentCharacters = 200_000,
                MaxImageDataCharacters = 1_000_000,
                MaxElements = 2_000,
                MaxDepth = 64,
                MaxAttributeLength = 100_000,
                MaxGeometryWork = 100_000
            },

            // A resolver holds the count of one render, so a new one is made for every input
            ImageResolver = new FolderImageResolver(
                AppContext.BaseDirectory,
                [new RasterImageSource()],
                new FolderImageResolverOptions
                {
                    FileAccess = FileAccessPolicy.FromDelegate(
                        "fuzz-deny-all",
                        _ => FileAccessDecision.Deny("The fuzz harness denies all file access.")),
                    MaxDecodedPixels = 1_000_000
                })
        };

        try
        {
            using var stream = new MemoryStream(data.ToArray(), false);
            using var surface = SvgCodec.Load(stream, Size, Size, null, options);
        }
        catch (InvalidDataException)
        {
            // A malformed document, or one over a read budget: the documented outcome
        }
    }
}
