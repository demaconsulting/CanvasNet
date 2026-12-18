using System.Globalization;
using System.Text;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// SvgRenderSupport.Unsupported.cs - reports of features the codec cannot draw, through SvgLoadOptions.UnsupportedFeatureHandler
// (see SvgUnsupportedFeature).
//
// Text is the content a reader misses most when it silently disappears, so every way a text (or a part of one) is
// dropped reports svg-text-not-drawn, and every feature a drawn text uses but the codec ignores reports
// svg-text-unsupported. Detection never changes what is painted: the painter does exactly what it did before, and the
// collector only records. The collector is created only when a handler is set, and the bounds and position-binding
// pre-passes never report, so a document is reported once, for what is painted.
internal static partial class SvgRenderSupport
{
    /// <summary>The most distinct features or reasons a report names; further ones are counted as "and more".</summary>
    private const int MaxReportedFeatures = 16;

    /// <summary>The most characters of an element's text a report quotes.</summary>
    private const int MaxReportedTextCharacters = 24;

    /// <summary>
    ///     Collects the reports of one render and hands them to the host after painting, one per code.
    /// </summary>
    /// <param name="handler">The host callback.</param>
    /// <remarks>
    ///     Per code it keeps the first element (for the message), the distinct elements (for the count) and the distinct
    ///     features or reasons (sorted, capped at <see cref="MaxReportedFeatures"/>), so a hostile document cannot make
    ///     the collection large. Not thread-safe: it belongs to one render on one thread.
    /// </remarks>
    internal sealed class UnsupportedFeatureCollector(Action<SvgUnsupportedFeature> handler)
    {
        /// <summary>The codes in report order.</summary>
        private static readonly string[] CodeOrder = [SvgUnsupportedFeature.TextNotDrawnCode, SvgUnsupportedFeature.TextUnsupportedCode];

        /// <summary>The collected entries per code.</summary>
        private readonly Dictionary<string, Entry> _entries = [with(StringComparer.Ordinal)];

        /// <summary>The elements whose skipped content was already scanned for text.</summary>
        private readonly HashSet<object> _scanned = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        ///     Marks an element as scanned for skipped text.
        /// </summary>
        /// <param name="element">The skipped element.</param>
        /// <returns><see langword="true"/> the first time; <see langword="false"/> when it was already scanned.</returns>
        public bool TryBeginScan(object element) => _scanned.Add(element);

        /// <summary>
        ///     Records one feature or reason for an element, the plain-value core used by the
        ///     model renderer.
        /// </summary>
        /// <param name="code">The code.</param>
        /// <param name="feature">The feature or reason.</param>
        /// <param name="element">The identity of the element the report is about, compared by reference.</param>
        /// <param name="describe">Describes the element for the message; called only for the first element of a code.</param>
        public void Add(string code, string feature, object element, Func<string> describe)
        {
            if (!_entries.TryGetValue(code, out var entry))
            {
                entry = new Entry(describe());
                _entries[code] = entry;
            }

            entry.Elements.Add(element);
            if (entry.Features.Count < MaxReportedFeatures || entry.Features.Contains(feature))
            {
                entry.Features.Add(feature);
            }
            else
            {
                entry.MoreFeatures = true;
            }
        }

        /// <summary>
        ///     Calls the handler once per collected code, in code order.
        /// </summary>
        public void Report()
        {
            foreach (var code in CodeOrder)
            {
                if (!_entries.TryGetValue(code, out var entry))
                {
                    continue;
                }

                var features = string.Join(", ", entry.Features) + (entry.MoreFeatures ? ", and more" : string.Empty);
                var count = entry.Elements.Count;
                var where = count == 1 ? "1 element" : $"{count.ToString(CultureInfo.InvariantCulture)} elements";
                var what = code == SvgUnsupportedFeature.TextNotDrawnCode ? "text is not drawn" : "text is drawn without";
                handler(new SvgUnsupportedFeature
                {
                    Code = code,
                    Count = count,
                    Message = $"{what}: {features} ({where}; first: {entry.First})"
                });
            }
        }

        /// <summary>
        ///     Names an element for a message from plain values, the core used by the model
        ///     renderer.
        /// </summary>
        /// <param name="localName">The element's local name.</param>
        /// <param name="id">The element's <c>id</c>, or <see langword="null"/>.</param>
        /// <param name="texts">The character data of the element and its descendants, in document order; read lazily.</param>
        /// <returns>For example <c>&lt;text id="title"&gt; 'Quarterly results'</c>.</returns>
        internal static string DescribeElement(string localName, string? id, IEnumerable<string> texts)
        {
            var name = id == null ? $"<{localName}>" : $"<{localName} id=\"{id}\">";

            // Only as much of the text as is quoted is read, so a huge element costs little
            var quoted = new StringBuilder();
            var pendingSpace = false;
            foreach (var value in texts)
            {
                foreach (var c in value)
                {
                    if (char.IsWhiteSpace(c))
                    {
                        pendingSpace = quoted.Length > 0;
                        continue;
                    }

                    if (quoted.Length >= MaxReportedTextCharacters)
                    {
                        return $"{name} '{quoted}...'";
                    }

                    if (pendingSpace)
                    {
                        quoted.Append(' ');
                        pendingSpace = false;
                    }

                    quoted.Append(c);
                }
            }

            return quoted.Length == 0 ? name : $"{name} '{quoted}'";
        }

        /// <summary>
        ///     The collected state of one code.
        /// </summary>
        /// <param name="first">The description of the first element.</param>
        private sealed class Entry(string first)
        {
            /// <summary>Gets the description of the first element.</summary>
            public string First { get; } = first;

            /// <summary>Gets the distinct elements.</summary>
            public HashSet<object> Elements { get; } = new(ReferenceEqualityComparer.Instance);

            /// <summary>Gets the distinct features or reasons, sorted.</summary>
            public SortedSet<string> Features { get; } = [with(StringComparer.Ordinal)];

            /// <summary>Gets or sets a value indicating whether features beyond the cap were dropped.</summary>
            public bool MoreFeatures { get; set; }
        }
    }
}
