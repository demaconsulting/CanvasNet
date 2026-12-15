using System.Text;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     Loads an SVG document into the typed model: a hardened, budgeted XML read into a flat arena, then a
///     binder that applies the CSS cascade and produces typed nodes.
/// </summary>
/// <remarks>
///     <para>
///         The reader never builds an <c>XElement</c>, never resolves a DTD or an external resource, and never
///         performs I/O beyond reading the stream it is given. Unknown elements are dropped with an
///         <see cref="SvgDiagnostic"/> (and a tombstone); a malformed geometry attribute is stored as a deferred
///         fault on its node (see <see cref="SvgBinder"/>); a load budget of <see cref="SvgLimits"/> or a
///         malformed document fails the load with an <see cref="InvalidDataException"/>.
///     </para>
///     <para>The class is stateless and thread-safe; each call reads its own stream.</para>
/// </remarks>
internal static class SvgReader
{
    /// <summary>Reads an SVG document from a stream.</summary>
    /// <param name="stream">The readable stream; it is left open.</param>
    /// <returns>The typed document with its load findings.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="stream"/> is not readable.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the stream is not well-formed XML (the message names the line and column), declares a
    ///     DTD, has a root other than <c>svg</c>, or exceeds a load budget (see <see cref="SvgLimits"/>).
    /// </exception>
    public static SvgDocument Read(Stream stream)
    {
        // Phase A: stream into the arena while charging the budgets; phase B: bind typed nodes
        var raw = SvgRawDocument.Read(stream);
        return SvgBinder.Bind(raw);
    }

    /// <summary>Reads an SVG document from text.</summary>
    /// <param name="xml">The document text; an XML declaration, if present, must not name a non-UTF-8 encoding.</param>
    /// <returns>The typed document with its load findings.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="xml"/> is null.</exception>
    /// <exception cref="InvalidDataException">See <see cref="Read(Stream)"/>.</exception>
    public static SvgDocument Read(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return Read(stream);
    }
}
