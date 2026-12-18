using System.Globalization;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <content>
///     The SVG sheet of <see cref="MontageBuilder"/>: the same sheet as <see cref="ContactSheet"/> draws on pixels, written
///     as one SVG in which the inputs that can be written as SVG stay vector.
/// </content>
/// <remarks>
///     <para>
///         <b>Layout.</b> The layout is the one of the sheet of pixels (<see cref="ContactSheet.CalculateLayout"/>, so the
///         cell rectangles are equal and the sheet is at most <see cref="Surface.MaxDimension"/> pixels on a side), in user
///         units that are pixels: the root is <c>width</c> by <c>height</c> with a matching <c>viewBox</c>, a <c>rect</c> of
///         the background fills it, and each cell follows in row-major order, its image area at the origin of
///         <see cref="SheetLayout.CellOrigin"/>, then its label.
///     </para>
///     <para>
///         <b>Vector cells.</b> A MathML equation, a Mermaid or PlantUML diagram, and a Vega-Lite chart are written with
///         <see cref="SourceLoader.LoadSvgOutput(SourceInfo, SourceOptions)"/> at the same box and with the same options
///         as the pixels of the cell would be drawn (the sheet's background, the fragment of the input), and an SVG file
///         with <see cref="SvgFlattener.FlattenFile"/>, which embeds its links as a self-contained copy does and splices the
///         pictures it links that only CanvasNet draws. The picture is then placed in the image area of its cell by
///         <see cref="SvgPictureSplicer"/> exactly as an <c>image</c> element would place it: <c>xMidYMid meet</c> for
///         <see cref="FitMode.Contain"/> (the picture fills the limiting side and is centered, as
///         <c>Surface.FitInto</c> does) and <c>none</c> for <see cref="FitMode.Stretch"/>; its ids and the references to
///         them are prefixed (<c>cell1-</c>, <c>cell2-</c>, ...), so two copies of one diagram never share an id; it is
///         clipped to its cell; and nothing of the sheet can restyle it. An SVG file is drawn into the box by its own
///         <c>viewBox</c> and <c>preserveAspectRatio</c>, as the pixels of it are.
///     </para>
///     <para>
///         <b>Raster cells.</b> Every other input (a raster image, a page of a PDF, a presentation, or a drawing, an OpenSCAD
///         model), and a vector input that cannot be spliced (it refers to something outside itself, it has no usable size,
///         or it would exceed the element or depth limit of the SVG reader), is a PNG picture: the pixels the sheet of
///         pixels has in that cell (<see cref="ContactSheet.FitCell"/>, with the resampling filter of the sheet), as an
///         <c>image</c> element with a <c>data:image/png;base64</c> link at the size of the cell, so that its device
///         resolution is the one of the sheet of pixels. A vector input that falls back reports the warning
///         <see cref="VectorFallbackCode"/>.
///     </para>
///     <para>
///         <b>Labels.</b> A label is a <c>text</c> element at the position, size (14 pixels), and color of the label of the
///         sheet of pixels, cut to the width of the cell by the same rule, centered with <c>text-anchor="middle"</c>, in the
///         font family chain the diagram producers write (the bundled Liberation Sans, then Arial, Helvetica, and
///         <c>sans-serif</c>); the SVG writer escapes it, and a character XML cannot carry is replaced by U+FFFD. Every cell
///         also has the full label as the <c>title</c> of its group or picture, so a label that was cut stays readable.
///     </para>
///     <para>
///         <b>Limits.</b> The size of the sheet is charged as it grows (the SVG of each spliced picture and the data URI of
///         each PNG picture) against <see cref="MontageRequest.MaxOutputBytes"/>, and the written SVG is checked again
///         exactly: a sheet over it fails with <c>size-limit</c> before anything is written. The number of elements and the
///         depth of the sheet stay within <see cref="SvgLimits.MaxElements"/> and <see cref="SvgLimits.MaxDepth"/>, the
///         limits of the SVG reader, so any sheet that is written can be read back: a picture that would exceed them is a
///         PNG picture of its cell instead.
///     </para>
/// </remarks>
public static partial class MontageBuilder
{
    /// <summary>
    ///     The code of the warning for an input that was meant to be vector but was not spliced into the SVG sheet, so it was
    ///     embedded as a PNG picture.
    /// </summary>
    public const string VectorFallbackCode = "svg-montage-vector-fallback";

    /// <summary>
    ///     The elements the sheet adds around a spliced picture: the group that replaces the <c>image</c> element, the clip
    ///     path with its rectangle, and the clipped group.
    /// </summary>
    private const int SpliceOverheadElements = 4;

    /// <summary>
    ///     The levels the spliced picture is nested below the root of the sheet: the group, the clipped group, and the group
    ///     of the picture's own root.
    /// </summary>
    private const int SpliceOverheadDepth = 3;

    /// <summary>
    ///     The font families of a label: the bundled Liberation Sans, then the fonts with its metrics that ship with the
    ///     common systems, as the producers of diagrams write their sans-serif text.
    /// </summary>
    internal static readonly EquatableArray<string> LabelFamilies = new(["Liberation Sans", "Arial", "Helvetica", "sans-serif"]);

    /// <summary>
    ///     The SVG of a picture that is spliced into a cell.
    /// </summary>
    /// <param name="Document">The typed model of the picture.</param>
    /// <param name="Width">The width in pixels the picture was drawn at.</param>
    /// <param name="Height">The height in pixels the picture was drawn at.</param>
    /// <param name="Bytes">The size in bytes of the SVG text of the picture, which the sheet is charged.</param>
    /// <param name="Notes">The notes of the load.</param>
    private sealed record CellPicture(SvgDocument Document, int Width, int Height, long Bytes, IReadOnlyList<ImageDiagnostic> Notes);

    /// <summary>
    ///     Composes the sheet as SVG.
    /// </summary>
    /// <param name="infos">The facts about the inputs.</param>
    /// <param name="request">The request; its output is an SVG file.</param>
    /// <param name="cells">The cells that were planned.</param>
    /// <param name="layout">The geometry of the sheet.</param>
    /// <param name="inputs">The paths of the inputs, which the output may not be.</param>
    /// <returns>The layout, what was written, and what is reported about each cell.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>size-limit</c> when the sheet would exceed <see cref="MontageRequest.MaxOutputBytes"/>,
    ///     <c>corrupt-input</c> when the sheet cannot be written as SVG, the codes of <see cref="SourceLoader.Load(SourceInfo, SourceOptions)"/>
    ///     when an input cannot be loaded, and the codes of the staging of the output.
    /// </exception>
    private static MontageResult ExecuteSvg(
        IReadOnlyList<SourceInfo> infos, MontageRequest request, List<PlannedCell> cells, SheetLayout layout, List<string> inputs)
    {
        var sheet = new SvgSheet(request, layout);
        var placed = new List<MontageCell>();
        var index = 0;
        foreach (var group in cells.GroupBy(cell => cell.InputIndex))
        {
            // An input is opened once for all of its cells, and only when a cell needs its pixels
            var info = infos[group.Key];
            var boxed = SourceLoader.BoxOptions(info, CreateSourceOptions(request, info), layout.CellWidth, layout.CellHeight);
            SourceLoader.PageSource? source = null;
            try
            {
                foreach (var cell in group)
                {
                    var label = CreateLabel(info, cell.Page);
                    var (x, y) = layout.CellOrigin(index);
                    CellPicture? picture = null;
                    string? failure = null;
                    if (SourceLoader.CanWriteSvg(info.Format) && TryPicture(info, boxed, request, layout, out picture, out failure)
                        && sheet.TrySplice(picture!, x, y, label, index, out failure))
                    {
                        // The picture stays vector
                        var notes = info.Selection is { Diagnostics.Count: > 0 } selection ? [.. selection.Diagnostics, .. picture!.Notes] : picture!.Notes;
                        placed.Add(CreateCell(index, cell, info, x, y, picture.Width, picture.Height, label, notes, [], SvgFlattener.VectorMode));
                        sheet.AddLabel(label, x, y);
                        index++;
                        continue;
                    }

                    // Every other input, and a picture the sheet cannot hold, is a PNG picture of its cell (with a note)
                    source ??= SourceLoader.OpenPages(info, boxed);
                    using var loaded = source.ReadPage(cell.Page);
                    sheet.AddPicture(loaded.Surface, x, y, label);
                    IReadOnlyList<ImageDiagnostic> diagnostics = failure is null
                        ? loaded.Diagnostics
                        : [SvgFlattener.InputFallbackNote(Path.GetFileName(info.Path), failure, VectorFallbackCode), .. loaded.Diagnostics];
                    placed.Add(CreateCell(index, cell, info, x, y, loaded.Surface.Width, loaded.Surface.Height, label, diagnostics, loaded.Echo, SvgFlattener.RasterMode));
                    sheet.AddLabel(label, x, y);
                    index++;
                }
            }
            finally
            {
                source?.Dispose();
            }
        }

        var svg = sheet.Write();
        var staged = ImageWriter.StageSvg(svg, layout.Width, layout.Height, request.Output, inputs[0], request.Write);
        WriteResult written;
        try
        {
            written = staged.Commit();
        }
        finally
        {
            staged.Dispose();
        }

        return new MontageResult(layout, written, placed);
    }

    /// <summary>
    ///     Creates the report of one cell.
    /// </summary>
    /// <param name="index">The index of the cell.</param>
    /// <param name="cell">The planned cell.</param>
    /// <param name="info">The facts about the input.</param>
    /// <param name="x">The x position of the cell.</param>
    /// <param name="y">The y position of the cell.</param>
    /// <param name="width">The width of the input as it was loaded into the cell.</param>
    /// <param name="height">The height of the input as it was loaded into the cell.</param>
    /// <param name="label">The label.</param>
    /// <param name="diagnostics">The notes.</param>
    /// <param name="echo">The text a model printed.</param>
    /// <param name="mode">How the cell is in the sheet.</param>
    /// <returns>The cell.</returns>
    private static MontageCell CreateCell(
        int index,
        PlannedCell cell,
        SourceInfo info,
        int x,
        int y,
        int width,
        int height,
        string label,
        IReadOnlyList<ImageDiagnostic> diagnostics,
        IReadOnlyList<string> echo,
        string mode)
    {
        return new MontageCell(index, cell.InputIndex, info, cell.Page, x, y, width, height, label, diagnostics, echo) { Mode = mode };
    }

    /// <summary>
    ///     Writes the SVG of an input that can be written as SVG and checks that it can be spliced into its cell.
    /// </summary>
    /// <param name="info">The facts about the input.</param>
    /// <param name="boxed">The loading options of the input, with the box of the cell.</param>
    /// <param name="request">The request.</param>
    /// <param name="layout">The geometry of the sheet.</param>
    /// <param name="picture">The picture, when it can be spliced.</param>
    /// <param name="failure">Why the input is not kept as vector, when it is not.</param>
    /// <returns><see langword="true"/> when the picture can be spliced into a cell.</returns>
    /// <exception cref="ViewerException">Thrown with the codes of the loader when the input is broken, as for pixels.</exception>
    private static bool TryPicture(
        SourceInfo info, SourceOptions boxed, MontageRequest request, SheetLayout layout, out CellPicture? picture, out string? failure)
    {
        picture = null;
        failure = null;
        try
        {
            if (info.Format == SourceKind.Svg)
            {
                // The file is a self-contained picture drawn into the box by its own viewBox and aspect ratio, as its pixels are
                var flatten = new FlattenRequest(request.Output)
                {
                    Strict = request.Strict,
                    FileAccess = request.FileAccess,
                    MaxOutputBytes = request.MaxOutputBytes
                };
                var outcome = SvgFlattener.FlattenFile(Path.GetFullPath(info.Path), layout.CellWidth, layout.CellHeight, flatten);
                if (outcome.Picture is not { } flat)
                {
                    failure = outcome.Failure ?? "the file cannot be flattened";
                    return false;
                }

                var document = FitRootToBox(flat.Document, layout.CellWidth, layout.CellHeight, info);
                SvgPictureSplicer.Validate(document);
                picture = new CellPicture(document, layout.CellWidth, layout.CellHeight, flat.Bytes, outcome.Notes);
                return true;
            }

            var page = SourceLoader.LoadSvgOutput(info, boxed);
            if (page.Document is not { } model)
            {
                failure = "the SVG of the input has no model";
                return false;
            }

            SvgPictureSplicer.Validate(model);
            picture = new CellPicture(model, page.Width, page.Height, Encoding.UTF8.GetByteCount(page.Svg), page.Diagnostics);
            return true;
        }
        catch (SpliceException ex)
        {
            failure = ex.Message;
            return false;
        }
    }

    /// <summary>
    ///     Makes an SVG file fill the box of its cell the way its pixels do: its own <c>viewBox</c> and
    ///     <c>preserveAspectRatio</c> map it into the box, which then is its viewport.
    /// </summary>
    /// <param name="document">The model of the file.</param>
    /// <param name="width">The width of the box.</param>
    /// <param name="height">The height of the box.</param>
    /// <param name="info">The facts about the file, whose natural size is the <c>viewBox</c> of a file that has none.</param>
    /// <returns>The model whose root is the box in size.</returns>
    private static SvgDocument FitRootToBox(SvgDocument document, int width, int height, SourceInfo info)
    {
        var root = document.Root;
        var viewBox = root.ViewBox;
        if (viewBox is null)
        {
            var declared = root.Width is { } w && root.Height is { } h && SvgPictureSplicer.TryResolve(w, out var rootWidth)
                           && SvgPictureSplicer.TryResolve(h, out var rootHeight)
                ? (rootWidth, rootHeight)
                : ((double)info.Width, (double)info.Height);
            viewBox = new SvgViewBox(0, 0, (float)declared.Item1, (float)declared.Item2);
        }

        return new SvgDocument(
            root with { Width = SvgLength.User(width), Height = SvgLength.User(height), ViewBox = viewBox },
            document.Diagnostics,
            document.DroppedAttributes);
    }

    /// <summary>
    ///     The model of the SVG sheet as it grows: the background, and the cells and labels in order, charged against the
    ///     limits.
    /// </summary>
    /// <remarks>Not thread-safe: one per montage.</remarks>
    private sealed class SvgSheet
    {
        /// <summary>The request.</summary>
        private readonly MontageRequest _request;

        /// <summary>The geometry of the sheet.</summary>
        private readonly SheetLayout _layout;

        /// <summary>The children of the root, in order.</summary>
        private readonly List<SvgNode> _nodes = [];

        /// <summary>The size in bytes the sheet is charged so far.</summary>
        private long _bytes;

        /// <summary>The characters of embedded image data the sheet is charged so far (the part of <see cref="_bytes"/> the SVG reader charges to its image budget).</summary>
        private long _dataCharacters;

        /// <summary>The number of elements the sheet has so far.</summary>
        private int _elements;

        /// <summary>
        ///     Initializes a new instance of the <see cref="SvgSheet"/> class with the background.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <param name="layout">The geometry of the sheet.</param>
        public SvgSheet(MontageRequest request, SheetLayout layout)
        {
            _request = request;
            _layout = layout;
            _nodes.Add(new SvgRect
            {
                X = SvgLength.User(0),
                Y = SvgLength.User(0),
                Width = SvgLength.User(layout.Width),
                Height = SvgLength.User(layout.Height),
                Style = new SvgStyle { Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(request.Sheet.Background)) }
            });

            // The root and the background
            _elements = 2;
        }

        /// <summary>
        ///     Splices a picture into the image area of a cell.
        /// </summary>
        /// <param name="picture">The picture.</param>
        /// <param name="x">The x position of the cell.</param>
        /// <param name="y">The y position of the cell.</param>
        /// <param name="label">The full label, which is the title of the cell.</param>
        /// <param name="index">The index of the cell, which makes the prefix of its ids.</param>
        /// <param name="failure">Why the picture is not spliced, when it is not.</param>
        /// <returns><see langword="true"/> when the picture was spliced.</returns>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> as soon as the sheet would exceed the limit.</exception>
        public bool TrySplice(CellPicture picture, int x, int y, string label, int index, out string? failure)
        {
            failure = null;
            var size = SvgPictureSplicer.Measure(picture.Document);
            if (SpliceOverheadDepth + size.Depth > SvgLimits.MaxDepth)
            {
                failure = $"it would nest the sheet more than {SvgLimits.MaxDepth} levels deep";
                return false;
            }

            // The sheet keeps to the elements an SVG reader accepts: this cell, and a label and a title that follow
            if (_elements + size.Elements + SpliceOverheadElements + 2 > _request.MaxElements)
            {
                failure = $"it would give the sheet more than {_request.MaxElements} elements";
                return false;
            }

            var host = new SvgImage
            {
                AspectRatio = _request.Sheet.Fit == FitMode.Stretch ? new SvgAspectRatio(SvgAlign.None, false) : SvgAspectRatio.Default,
                Extras = new SvgExtras(Title: Clean(label))
            };
            var box = new SpliceBox(x, y, _layout.CellWidth, _layout.CellHeight);
            try
            {
                // The size is counted before the picture is copied
                var data = Math.Min(size.DataCharacters, picture.Bytes);
                Charge(picture.Bytes - data, data);
                _nodes.Add(SvgPictureSplicer.Splice(picture.Document, host, box, string.Create(CultureInfo.InvariantCulture, $"cell{index + 1}-")));
            }
            catch (SpliceException ex)
            {
                _bytes -= picture.Bytes;
                _dataCharacters -= Math.Min(size.DataCharacters, picture.Bytes);
                failure = ex.Message;
                return false;
            }

            _elements += size.Elements + SpliceOverheadElements + 1;
            return true;
        }

        /// <summary>
        ///     Adds the pixels of a cell as a PNG picture: what the sheet of pixels has in the image area of the cell.
        /// </summary>
        /// <param name="image">The loaded input.</param>
        /// <param name="x">The x position of the cell.</param>
        /// <param name="y">The y position of the cell.</param>
        /// <param name="label">The full label, which is the title of the picture.</param>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> as soon as the sheet would exceed the limit.</exception>
        public void AddPicture(Surface image, int x, int y, string label)
        {
            // The sheet stays a document the SVG reader accepts: the image, its title, and the label that follows must fit
            var needed = 2 + (_request.Sheet.Labels ? 1 : 0);
            if (_elements + needed > _request.MaxElements)
            {
                throw new ViewerException(
                    ErrorCodes.SizeLimit,
                    $"The SVG contact sheet would have more than {_request.MaxElements} elements, which an SVG reader does not accept.",
                    "Use fewer cells, or write a .png.");
            }

            using var cell = ContactSheet.FitCell(image, _layout, _request.Sheet);
            using var png = new MemoryStream();
            PngCodec.Save(cell, png);

            // The size is checked before the text of the link is made
            Charge(0, SvgFlattener.DataUriPrefix.Length + (4 * ((png.Length + 2) / 3)));
            var uri = SvgFlattener.DataUriPrefix + Convert.ToBase64String(png.GetBuffer(), 0, (int)png.Length);
            _nodes.Add(new SvgImage
            {
                X = SvgLength.User(x),
                Y = SvgLength.User(y),
                Width = SvgLength.User(_layout.CellWidth),
                Height = SvgLength.User(_layout.CellHeight),
                AspectRatio = new SvgAspectRatio(SvgAlign.None, false),
                Href = SvgHref.Parse(uri),
                Extras = new SvgExtras(Title: Clean(label))
            });
            _elements += 2;
        }

        /// <summary>
        ///     Adds the label of a cell, when the sheet has labels.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="x">The x position of the cell.</param>
        /// <param name="y">The y position of the cell.</param>
        public void AddLabel(string label, int x, int y)
        {
            if (!_request.Sheet.Labels)
            {
                return;
            }

            var placement = ContactSheet.PlaceLabel(label, x, y + _layout.CellHeight, _layout.CellWidth, _request.Sheet.Background);
            _nodes.Add(new SvgText
            {
                Style = new SvgStyle
                {
                    Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(placement.Color)),
                    FontFamily = SvgValue<EquatableArray<string>>.Of(LabelFamilies),
                    FontSize = SvgValue<SvgLength>.Of(SvgLength.User(ContactSheet.LabelFontSize)),
                    TextAnchor = SvgValue<SvgTextAnchor>.Of(SvgTextAnchor.Middle)
                },
                Space = SvgXmlSpace.Preserve,
                Position = new SvgTextPosition(
                    new EquatableArray<SvgLength>([SvgLength.User(placement.X)]),
                    new EquatableArray<SvgLength>([SvgLength.User(placement.Baseline)]),
                    default,
                    default,
                    default,
                    null),
                Content = new EquatableArray<SvgNode>([new SvgTextRun(Clean(placement.Text))])
            });
            _elements++;
        }

        /// <summary>
        ///     Writes the sheet as SVG text.
        /// </summary>
        /// <returns>The SVG text.</returns>
        /// <exception cref="ViewerException">
        ///     Thrown with code <c>corrupt-input</c> when the sheet cannot be written as SVG, and <c>size-limit</c> when its text
        ///     is over the limit.
        /// </exception>
        public string Write()
        {
            var root = new SvgRoot
            {
                Width = SvgLength.User(_layout.Width),
                Height = SvgLength.User(_layout.Height),
                ViewBox = new SvgViewBox(0, 0, _layout.Width, _layout.Height),
                Children = new EquatableArray<SvgNode>([.. _nodes])
            };
            var document = new SvgDocument(root);
            string text;
            try
            {
                text = SvgWriter.WriteToString(document);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                throw new ViewerException(ErrorCodes.CorruptInput, $"The contact sheet cannot be written as SVG: {ex.Message}", null, ex);
            }

            // Exactly what the reader will count: the characters of the text, and those of them that are embedded image data
            CheckBudgets(Encoding.UTF8.GetByteCount(text), text.Length, SvgReadBudget.ImageDataCharacters(document));
            return text;
        }

        /// <summary>
        ///     Counts a growth of the sheet against the limits.
        /// </summary>
        /// <param name="text">The bytes of the growth that are not embedded image data.</param>
        /// <param name="data">The characters of the growth that are embedded image data.</param>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the sheet would exceed a limit.</exception>
        private void Charge(long text, long data)
        {
            _bytes += text + data;
            _dataCharacters += data;
            CheckBudgets(_bytes, _bytes, _dataCharacters);
        }

        /// <summary>
        ///     Refuses a sheet that is larger than the limit of the request, or than the SVG reader accepts: more characters that
        ///     are not embedded image data than its document budget, or more embedded image data than its image budget.
        /// </summary>
        /// <param name="bytes">The size of the sheet in bytes, or a lower bound of it.</param>
        /// <param name="characters">The characters of the sheet, or a lower bound of them.</param>
        /// <param name="dataCharacters">The characters of embedded image data in it.</param>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when a limit is exceeded.</exception>
        private void CheckBudgets(long bytes, long characters, long dataCharacters)
        {
            if (bytes > _request.MaxOutputBytes)
            {
                throw new ViewerException(
                    ErrorCodes.SizeLimit,
                    $"The SVG contact sheet would be larger than {_request.MaxOutputBytes} bytes.",
                    "Use fewer or smaller cells, a smaller --cell, or write a .png.");
            }

            if (SvgReadBudget.Violation(characters, dataCharacters) is { } violation)
            {
                throw new ViewerException(
                    ErrorCodes.SizeLimit,
                    $"The SVG contact sheet would have {violation}.",
                    "Use fewer or smaller cells, a smaller --cell, or write a .png.");
            }
        }
        /// <summary>
        ///     Replaces the characters XML cannot carry, so that the sheet can always be written.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>The text, with each character that is not an XML character replaced by U+FFFD.</returns>
        private static string Clean(string text)
        {
            var builder = new StringBuilder(text.Length);
            foreach (var rune in text.EnumerateRunes())
            {
                // The characters of XML 1.0: tab, line feed, carriage return, and the ranges of printable characters
                var value = rune.Value;
                var valid = value is 0x9 or 0xA or 0xD or (>= 0x20 and <= 0xD7FF) or (>= 0xE000 and <= 0xFFFD) or (>= 0x10000 and <= 0x10FFFF);
                builder.Append(valid ? rune.ToString() : "\uFFFD");
            }

            return builder.ToString();
        }
    }
}
