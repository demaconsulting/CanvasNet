using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Legacy golden baselines: a small set of documents rendered by <c>SvgCodec</c> (the element path) whose output
///     hashes were recorded from the code before the helpers were refactored for the model renderer, so a change that
///     alters both render paths identically (which the dual-path parity harness cannot see) is caught.
/// </summary>
/// <remarks>
///     Each hash covers the raster size, every pixel byte, and the code and count of every hint. The documents contain no
///     text and use no system font, so the hashes do not depend on the machine. When a hash differs after a deliberate
///     change of the renderer's output, record the new value from the failure message and say why in the commit.
/// </remarks>
public class SvgLegacyGoldenTests
{
    /// <summary>The SVG namespace declaration of an inline document.</summary>
    private const string Ns = "xmlns=\"http://www.w3.org/2000/svg\"";

    /// <summary>The documents and the recorded hash of the element path's output for each.</summary>
    private static readonly (string Name, string Svg, string Hash)[] Cases =
    [
        (
            "lengths-units",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><rect x=\"1in\" y=\"0.5cm\" width=\"20mm\" height=\"12pt\" fill=\"teal\"/><rect x=\"5pc\" y=\"30\" width=\"10%\" height=\"15%\" fill=\"gold\" stroke=\"black\" stroke-width=\"2q\"/><circle cx=\"60\" cy=\"70\" r=\"10416.6666in\" fill=\"none\"/></svg>",
            "139B1D4EBE6550907B397F26721DBB3BB3416C99852DB0AE71F66548716AD6F9"),
        (
            "strokes-dashes-caps-joins",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><path d=\"M10 80 L40 20 L70 80 L90 30\" fill=\"none\" stroke=\"navy\" stroke-width=\"7\" stroke-linecap=\"round\" stroke-linejoin=\"bevel\" stroke-dasharray=\"9 4\" stroke-dashoffset=\"3\"/><polyline points=\"10,10 50,40 90,10\" fill=\"none\" stroke=\"crimson\" stroke-width=\"5\" stroke-miterlimit=\"2\" stroke-opacity=\"0.5\"/></svg>",
            "ADF8D45FBF08429874C1A4B99262B3E6672D201EB9D06459C21D4870C99B09ED"),
        (
            "shapes-rounded-and-evenodd",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><rect x=\"10\" y=\"10\" width=\"60\" height=\"40\" rx=\"8\" ry=\"4\" fill=\"#4682b4\" stroke=\"black\"/><ellipse cx=\"50\" cy=\"70\" rx=\"35\" ry=\"15\" fill=\"orange\" fill-opacity=\"0.6\"/><path d=\"M20 20 H80 V80 H20 Z M35 35 V65 H65 V35 Z\" fill=\"purple\" fill-rule=\"evenodd\" opacity=\"0.5\"/><path d=\"M10 90 A 30 20 30 1 1 60 90\" fill=\"none\" stroke=\"green\"/></svg>",
            "59DD392A68E6EFC1DE4259895F20F00D03AD2AB80E43E3EF3A1A4CA0FD9C93C0"),
        (
            "gradients-linear-radial",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><linearGradient id=\"l\" x1=\"0\" y1=\"0\" x2=\"1\" y2=\"1\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\" stop-opacity=\"0.5\"/></linearGradient><radialGradient id=\"r\" cx=\"0.3\" cy=\"0.3\" r=\"0.6\" fx=\"0.2\" fy=\"0.2\" spreadMethod=\"reflect\" gradientTransform=\"rotate(20)\"><stop offset=\"0\" stop-color=\"yellow\"/><stop offset=\"1\" stop-color=\"green\"/></radialGradient></defs><rect width=\"60\" height=\"60\" fill=\"url(#l)\"/><circle cx=\"65\" cy=\"65\" r=\"30\" fill=\"url(#r)\" stroke=\"url(#l)\" stroke-width=\"4\"/></svg>",
            "1DA8869074861B10C54B546ED88A78E6565046C5D3DF688265CD23B786184F57"),
        (
            "structure-use-symbol-transforms",
            $"<svg {Ns} viewBox=\"0 0 100 100\" preserveAspectRatio=\"xMaxYMin slice\" width=\"100\" height=\"60\"><defs><symbol id=\"s\" viewBox=\"0 0 20 10\"><rect width=\"20\" height=\"10\" fill=\"#ddd\"/><circle cx=\"10\" cy=\"5\" r=\"4\" fill=\"crimson\"/></symbol><g id=\"g\" fill=\"seagreen\"><rect width=\"10\" height=\"10\"/></g></defs><use href=\"#s\" x=\"5\" y=\"5\" width=\"60\" height=\"30\"/><use href=\"#g\" transform=\"translate(70 60) rotate(30) scale(2 1) skewX(10)\"/><g transform=\"matrix(1 0.2 -0.2 1 10 50)\" opacity=\"0.7\"><rect width=\"20\" height=\"20\" fill=\"blue\"/></g></svg>",
            "EDE870EE0846144E49CD399438906D4C110738736B801DF151EACEE9BF550F1A"),
        (
            "hints-arrowhead",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><line x1=\"10\" y1=\"50\" x2=\"80\" y2=\"50\" stroke=\"black\" stroke-width=\"2\"/><polygon points=\"80,44 92,50 80,56\" fill=\"black\"/></svg>",
            "A12C48A468421B5699B27C60C0632176C7A606D251AB7F140B67D0C872CDF8D9")
    ];

    /// <summary>Gets the names of the golden cases, one test row each.</summary>
    /// <returns>The theory rows.</returns>
    public static TheoryData<string> CaseNames()
    {
        var data = new TheoryData<string>();
        foreach (var (name, _, _) in Cases)
        {
            data.Add(name);
        }

        return data;
    }

    /// <summary>
    ///     Proves that the element path still renders each baseline document to exactly the recorded output, which
    ///     pins the shared helpers (length, stroke, shape, gradient, structure, and hint code) to their behavior before
    ///     the model renderer was added.
    /// </summary>
    /// <param name="name">The name of the baseline document.</param>
    [Theory]
    [MemberData(nameof(CaseNames))]
    public void SvgCodec_LegacyBaseline_RendersTheRecordedOutput(string name)
    {
        // Arrange
        var (_, svg, expected) = Cases.Single(c => c.Name == name);
        var hints = new List<SvgHint>();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));

        // Act
        using var surface = SvgCodec.Load(stream, 128, 96, null, new SvgLoadOptions { UseSystemFonts = false, HintHandler = hints.Add });
        var actual = Hash(surface, hints);

        // Assert
        Assert.True(expected == actual, $"{name}: recorded {expected} but rendered {actual}.");
        Assert.True(name != "hints-arrowhead" || hints.Count > 0, "The arrowhead baseline must report a hint.");
    }

    /// <summary>Hashes a render: the size, every pixel byte, and the code and count of every hint.</summary>
    /// <param name="surface">The rendered surface.</param>
    /// <param name="hints">The hints reported.</param>
    /// <returns>The SHA-256 as upper-case hexadecimal.</returns>
    private static string Hash(Surface surface, List<SvgHint> hints)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{surface.Width}x{surface.Height}")));
        for (var y = 0; y < surface.Height; y++)
        {
            hash.AppendData(surface.GetRowSpanBytes(y));
        }

        foreach (var hint in hints)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"|{hint.Code}:{hint.Count}")));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
