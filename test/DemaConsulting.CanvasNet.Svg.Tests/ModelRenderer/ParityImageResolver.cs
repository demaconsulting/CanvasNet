using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Positions;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     A deterministic image resolver for the parity harness: it answers a few well-known links with generated pictures and
///     records every request, so that the two render paths can be compared on what they asked the host for.
/// </summary>
internal sealed class ParityImageResolver : IImagePositionResolver
{
    /// <summary>The requests in the order they were made, as <c>href@width x height</c>.</summary>
    private readonly List<string> _requests = [];

    /// <summary>Gets the requests in the order they were made.</summary>
    public IReadOnlyList<string> Requests => _requests;

    /// <inheritdoc/>
    public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
    {
        _requests.Add($"{href}@{pixelWidth}x{pixelHeight}");
        return href switch
        {
            "none.png" => null,
            "tall.png" => Stripes(6, 12),
            "wide.png" => Stripes(20, 10),
            "exact.png" => Stripes(pixelWidth, pixelHeight),
            "huge.png" => Stripes(Math.Min(pixelWidth * 20, 3000), Math.Min(pixelHeight * 20, 3000)),
            _ => null
        };
    }

    /// <inheritdoc/>
    public ImageResolution? ResolveWithPositions(string href, int pixelWidth, int pixelHeight, PositionSelection positions)
    {
        var surface = Resolve(href, pixelWidth, pixelHeight);
        return surface is null
            ? null
            : new ImageResolution(surface)
            {
                Positions =
                [
                    new("node", "a") { Pixel = new PositionPoint(surface.Width / 4.0, surface.Height / 2.0) },
                    new("node", "b") { Pixel = new PositionPoint(surface.Width * 0.75, surface.Height / 2.0) },
                    new("node", "dup") { Pixel = new PositionPoint(1, 1) },
                    new("node", "dup") { Pixel = new PositionPoint(2, 2) },
                    new("node", "blank")
                ]
            };
    }

    /// <summary>Creates a picture of horizontal color bands with a distinct top-left corner.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The picture.</returns>
    private static Surface Stripes(int width, int height)
    {
        var surface = new Surface(width, height);
        for (var y = 0; y < height; y++)
        {
            var row = surface.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                row[x] = (y * 3 / height) switch
                {
                    0 => new Rgba32(220, 40, 40, 255),
                    1 => new Rgba32(40, 200, 60, 255),
                    _ => new Rgba32((byte)(40 + (x * 150 / Math.Max(1, width))), 60, 220, 255)
                };
            }
        }

        surface.GetRowSpan(0)[0] = new Rgba32(0, 0, 0, 255);
        return surface;
    }
}
