using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Rendering;
using RenderCanvas = DemaConsulting.CanvasNet.Rendering.Canvas;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The options of a contact sheet.
/// </summary>
/// <remarks>
///     Every member is an optional init property whose default is what the <c>canvasnet montage</c> command uses when the
///     option is not given, so <c>new SheetOptions()</c> is the command's default sheet.
/// </remarks>
public sealed record SheetOptions
{
    /// <summary>
    ///     Gets the number of columns, 1 to <see cref="ContactSheet.MaxColumns"/>, or 0 (the default) for the ceiling of
    ///     the square root of the number of images.
    /// </summary>
    public int Columns { get; init; }

    /// <summary>
    ///     Gets the width in pixels of the image area of a cell, at least <see cref="ContactSheet.MinCell"/>; the default
    ///     is <see cref="ContactSheet.DefaultCellSize"/>.
    /// </summary>
    public int CellWidth { get; init; } = ContactSheet.DefaultCellSize;

    /// <summary>
    ///     Gets the height in pixels of the image area of a cell, at least <see cref="ContactSheet.MinCell"/>; the
    ///     default is <see cref="ContactSheet.DefaultCellSize"/>.
    /// </summary>
    public int CellHeight { get; init; } = ContactSheet.DefaultCellSize;

    /// <summary>
    ///     Gets the space in pixels between cells (and between a label strip and the next row), 0 or more; the default is
    ///     <see cref="ContactSheet.DefaultSpacing"/>.
    /// </summary>
    public int Spacing { get; init; } = ContactSheet.DefaultSpacing;

    /// <summary>
    ///     Gets the space in pixels around the sheet, 0 or more; the default is <see cref="ContactSheet.DefaultPadding"/>.
    /// </summary>
    public int Padding { get; init; } = ContactSheet.DefaultPadding;

    /// <summary>
    ///     Gets the opaque color of the sheet, of the margin of a contained image, and of the label strips; opaque white
    ///     by default.
    /// </summary>
    public Rgba32 Background { get; init; } = new(255, 255, 255, 255);

    /// <summary>
    ///     Gets a value indicating whether a label strip is reserved below each cell image and the labels are drawn;
    ///     <see langword="false"/> by default.
    /// </summary>
    /// <remarks>
    ///     <see cref="MontageBuilder"/> labels a cell with the file name of its input (without the folder), followed by
    ///     <c> p</c> and the 1-based page number for a page of a document (<c>deck.pptx p3</c>); the label is also reported
    ///     as <see cref="MontageCell.Label"/>. It is drawn centered below the cell in the bundled Liberation Sans at
    ///     <see cref="ContactSheet.LabelFontSize"/> pixels, black on a light background and white on a dark one, and cut with
    ///     <c>...</c> when it is wider than the cell. With <see cref="ContactSheet"/> directly, the label is whatever
    ///     text you pass to <see cref="ContactSheet.Add(Surface, string?)"/>.
    /// </remarks>
    public bool Labels { get; init; }

    /// <summary>
    ///     Gets how an image is fitted into its cell; <see cref="FitMode.Contain"/> by default.
    /// </summary>
    public FitMode Fit { get; init; } = FitMode.Contain;

    /// <summary>
    ///     Gets the resampling filter of a fit; <see cref="ResamplingMode.Auto"/> by default.
    /// </summary>
    public ResamplingMode Filter { get; init; } = ResamplingMode.Auto;
}

/// <summary>
///     The geometry of a contact sheet, derived from the number of images and the options.
/// </summary>
/// <param name="Count">The number of cells.</param>
/// <param name="Columns">The number of columns.</param>
/// <param name="Rows">The number of rows.</param>
/// <param name="CellWidth">The width of the image area of a cell.</param>
/// <param name="CellHeight">The height of the image area of a cell.</param>
/// <param name="LabelHeight">The height of the label strip below each cell image: 22, or 0 without labels.</param>
/// <param name="Spacing">The space between cells.</param>
/// <param name="Padding">The space around the sheet.</param>
/// <param name="Width">The width of the sheet in pixels.</param>
/// <param name="Height">The height of the sheet in pixels.</param>
public readonly record struct SheetLayout(
    int Count,
    int Columns,
    int Rows,
    int CellWidth,
    int CellHeight,
    int LabelHeight,
    int Spacing,
    int Padding,
    int Width,
    int Height)
{
    /// <summary>
    ///     Gets the position of the top-left corner of the image area of a cell.
    /// </summary>
    /// <param name="index">The 0-based index of the cell, in row-major order.</param>
    /// <returns>
    ///     <c>(Padding + column * (CellWidth + Spacing), Padding + row * (CellHeight + LabelHeight + Spacing))</c>, where the
    ///     column is <c>index % Columns</c> and the row is <c>index / Columns</c>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the index is not a cell of the sheet.</exception>
    public (int X, int Y) CellOrigin(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);

        var column = index % Columns;
        var row = index / Columns;
        return (Padding + (column * (CellWidth + Spacing)), Padding + (row * (CellHeight + LabelHeight + Spacing)));
    }
}

/// <summary>
///     A contact sheet: a grid of images, each fitted into a cell, optionally labeled, composed one at a time.
/// </summary>
/// <remarks>
///     <para>
///         The sheet is allocated and cleared to the background when the object is created; each call to
///         <see cref="Add"/> fits one image into its cell, copies it onto the sheet, and draws its label, so the memory
///         in use is the sheet plus the image being added. The caller loads an image, adds it, and disposes it before it
///         loads the next.
///     </para>
///     <para>
///         Labels are drawn with the Rendering text renderer and the bundled Liberation Sans font (never a system
///         font), so the same inputs give the same pixels on every machine.
///     </para>
///     <para>
///         Dispose the sheet, or take its pixels with <c>Detach</c> and dispose that surface. <see cref="Add"/> does not
///         take ownership of the image you pass; dispose it yourself.
///     </para>
/// </remarks>
public sealed class ContactSheet : IDisposable
{
    /// <summary>The height in pixels of the label strip below a cell image.</summary>
    public const int LabelHeight = 22;

    /// <summary>The size in pixels of the label text.</summary>
    public const int LabelFontSize = 14;

    /// <summary>The smallest width or height in pixels of a cell image area.</summary>
    public const int MinCell = 16;

    /// <summary>The largest number of columns.</summary>
    public const int MaxColumns = 64;

    /// <summary>The default width and height in pixels of the image area of a cell: 256.</summary>
    public const int DefaultCellSize = 256;

    /// <summary>The default space in pixels between cells: 8.</summary>
    public const int DefaultSpacing = 8;

    /// <summary>The default space in pixels around the sheet: 8.</summary>
    public const int DefaultPadding = 8;

    /// <summary>The text that replaces the end of a label that is too wide.</summary>
    private const string Ellipsis = "...";

    /// <summary>The geometry of the sheet.</summary>
    private readonly SheetLayout _layout;

    /// <summary>The options of the sheet.</summary>
    private readonly SheetOptions _options;

    /// <summary>The pixels of the sheet; <see langword="null"/> once handed to the caller.</summary>
    private Surface? _sheet;

    /// <summary>The number of images added so far.</summary>
    private int _added;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ContactSheet"/> class and allocates the sheet.
    /// </summary>
    /// <param name="count">The number of images that will be added, at least 1.</param>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when the background is not opaque.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for the invalid values listed at <see cref="CalculateLayout"/>.</exception>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the sheet would be larger than the maximum.</exception>
    public ContactSheet(int count, SheetOptions options)
    {
        _layout = CalculateLayout(count, options);
        _options = options;
        _sheet = new Surface(_layout.Width, _layout.Height);
        _sheet.Clear(options.Background);
    }

    /// <summary>
    ///     Gets the geometry of the sheet.
    /// </summary>
    public SheetLayout Layout => _layout;

    /// <summary>
    ///     Calculates the geometry of a sheet without allocating it.
    /// </summary>
    /// <param name="count">The number of images, at least 1.</param>
    /// <param name="options">The options.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when the background is not opaque.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when the count is less than 1, the columns are not 0 or 1 to 64, a cell side is below 16, the spacing or
    ///     padding is negative, or the fit mode or the filter is not defined.
    /// </exception>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the sheet would be larger than the maximum on a side.</exception>
    /// <remarks>
    ///     With <c>rows = ceil(count / columns)</c> (the columns being the ceiling of the square root of the count when
    ///     <c>Columns</c> is 0), <c>width = 2 padding + columns cellWidth + (columns - 1) spacing</c> and
    ///     <c>height = 2 padding + rows (cellHeight + labelHeight) + (rows - 1) spacing</c>, the label height being 22 with
    ///     labels and 0 without.
    /// </remarks>
    public static SheetLayout CalculateLayout(int count, SheetOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Columns);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Columns, MaxColumns);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.CellWidth, MinCell);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.CellHeight, MinCell);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Spacing);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Padding);
        if (options.Background.A != 255)
        {
            throw new ArgumentException("The background must be opaque.", nameof(options));
        }

        if (!Enum.IsDefined(options.Fit))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Fit, "The fit mode is not defined.");
        }

        if (!Enum.IsDefined(options.Filter))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Filter, "The resampling filter is not defined.");
        }

        var columns = options.Columns == 0 ? AutomaticColumns(count) : options.Columns;
        var rows = (count + columns - 1) / columns;
        var labelHeight = options.Labels ? LabelHeight : 0;
        var width = (2L * options.Padding) + ((long)columns * options.CellWidth) + ((columns - 1L) * options.Spacing);
        var height = (2L * options.Padding) + ((long)rows * (options.CellHeight + labelHeight)) + ((rows - 1L) * options.Spacing);
        if (width > Surface.MaxDimension || height > Surface.MaxDimension)
        {
            throw new ViewerException(
                ErrorCodes.SizeLimit,
                $"The contact sheet would be {width}x{height} pixels, which is larger than the maximum of {Surface.MaxDimension} pixels per side.",
                "Use a smaller cell size, more columns, or less spacing and padding.");
        }

        return new SheetLayout(
            count,
            columns,
            rows,
            options.CellWidth,
            options.CellHeight,
            labelHeight,
            options.Spacing,
            options.Padding,
            (int)width,
            (int)height);
    }

    /// <summary>
    ///     Fits an image into the next cell, copies it onto the sheet, and draws its label.
    /// </summary>
    /// <param name="image">The image; it is not modified or disposed.</param>
    /// <param name="label">The label, or <see langword="null"/> for none; ignored when the sheet has no labels.</param>
    /// <returns>The position of the top-left corner of the cell's image area.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when every cell is already filled, or the sheet was handed out with <see cref="Detach"/>.</exception>
    /// <remarks>
    ///     The image is fitted with <see cref="Surface.FitInto"/> (a contained image keeps its aspect ratio, is
    ///     scaled to fill the limiting side, and is centered; a stretched image fills the cell) and any transparency is
    ///     flattened over the background. The label is the text cut to the cell width with <see cref="FitLabel"/>, drawn
    ///     centered in the strip below the cell image in 14-pixel text, black on a light background and white on a dark one
    ///     (luma below 128).
    /// </remarks>
    public (int X, int Y) Add(Surface image, string? label)
    {
        ArgumentNullException.ThrowIfNull(image);
        var sheet = _sheet ?? throw new InvalidOperationException("The contact sheet was handed out with Detach.");
        if (_added >= _layout.Count)
        {
            throw new InvalidOperationException($"The contact sheet has room for {_layout.Count} images.");
        }

        var (x, y) = _layout.CellOrigin(_added);
        _added++;

        using (var fitted = FitCell(image, _layout, _options))
        {
            sheet.CopyFrom(fitted, x, y);
        }

        if (_options.Labels && label != null)
        {
            DrawLabel(sheet, x, y + _layout.CellHeight, label);
        }

        return (x, y);
    }

    /// <summary>
    ///     Fits an image into the image area of a cell and flattens any transparency over the background: the pixels of the
    ///     cell, as <see cref="Add"/> copies them onto the sheet.
    /// </summary>
    /// <param name="image">The image; it is not modified or disposed.</param>
    /// <param name="layout">The geometry of the sheet, which gives the size of the cell.</param>
    /// <param name="options">The options of the sheet: fit, background, and filter.</param>
    /// <returns>The opaque cell image, exactly the size of the cell; the caller disposes it.</returns>
    internal static Surface FitCell(Surface image, SheetLayout layout, SheetOptions options)
    {
        var fitted = image.FitInto(layout.CellWidth, layout.CellHeight, options.Fit, options.Background, options.Filter);
        if (!fitted.HasTransparency())
        {
            return fitted;
        }

        try
        {
            return fitted.FlattenOver(options.Background);
        }
        finally
        {
            fitted.Dispose();
        }
    }

    /// <summary>
    ///     Where and how the label of a cell is drawn: what <see cref="MontageBuilder"/> writes below a cell with
    ///     <see cref="SheetOptions.Labels"/>, for the pixel sheet and the SVG sheet alike.
    /// </summary>
    /// <param name="Text">The label cut to the width of the cell.</param>
    /// <param name="X">The x position of the middle of the text.</param>
    /// <param name="Baseline">The y position of the baseline of the text.</param>
    /// <param name="Color">The color of the text: black on a light background, white on a dark one.</param>
    internal readonly record struct LabelPlacement(string Text, float X, float Baseline, Rgba32 Color);

    /// <summary>
    ///     Decides where and how the label of a cell is drawn, in the bundled Liberation Sans at
    ///     <see cref="LabelFontSize"/> pixels, centered in the strip below the cell image.
    /// </summary>
    /// <param name="label">The label.</param>
    /// <param name="cellX">The x position of the cell's left edge.</param>
    /// <param name="stripTop">The y position of the top of the label strip.</param>
    /// <param name="cellWidth">The width of the cell, which the label is cut to.</param>
    /// <param name="background">The color of the sheet.</param>
    /// <returns>The placement.</returns>
    internal static LabelPlacement PlaceLabel(string label, int cellX, int stripTop, int cellWidth, Rgba32 background)
    {
        var font = SystemFontCatalog.LoadBundledFallback(serif: false, fixedPitch: false, bold: false, italic: false);
        var text = FitLabel(label, cellWidth, font, LabelFontSize);
        var metrics = TextRenderer.MeasureText(text, font, LabelFontSize);
        var luma = ((77 * background.R) + (150 * background.G) + (29 * background.B) + 128) >> 8;
        var color = luma < 128 ? new Rgba32(255, 255, 255, 255) : new Rgba32(0, 0, 0, 255);
        var baseline = stripTop + ((LabelHeight - (metrics.Ascent + metrics.Descent)) / 2) + metrics.Ascent;
        return new LabelPlacement(text, cellX + (cellWidth / 2f), baseline, color);
    }

    /// <summary>
    ///     Hands the sheet to the caller.
    /// </summary>
    /// <returns>The sheet; the caller owns it and must dispose it. It can be taken once.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the sheet was already handed out.</exception>
    public Surface Detach()
    {
        var sheet = _sheet ?? throw new InvalidOperationException("The contact sheet was already handed out with Detach.");
        _sheet = null;
        return sheet;
    }

    /// <summary>
    ///     Cuts a label to a width.
    /// </summary>
    /// <param name="text">The label.</param>
    /// <param name="maxWidth">The width in pixels the text may take.</param>
    /// <param name="font">The font the label is drawn with.</param>
    /// <param name="size">The text size in pixels.</param>
    /// <returns>
    ///     The text itself when it fits; otherwise the longest beginning of the text (in whole characters) that, followed
    ///     by the ASCII text <c>...</c>, fits - or just <c>...</c> when no beginning does.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> or <paramref name="font"/> is <see langword="null"/>.</exception>
    /// <remarks>
    ///     A thin adapter over <see cref="TextRenderer.TruncateToWidth"/>, which owns the cut rules. The shared
    ///     method returns an empty string when not even the ellipsis fits; a label must still show that something
    ///     was cut, so this method returns the ellipsis in that case. The one exception is a width that the empty
    ///     text itself fits, which stays empty (there is nothing to cut).
    /// </remarks>
    internal static string FitLabel(string text, int maxWidth, TrueTypeFont font, float size)
    {
        var fitted = TextRenderer.TruncateToWidth(text, font, size, maxWidth, Ellipsis);
        return fitted.Length != 0 || (text.Length == 0 && maxWidth >= 0) ? fitted : Ellipsis;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _sheet?.Dispose();
        _sheet = null;
    }

    /// <summary>
    ///     Finds the number of columns of a sheet that is as square as the cells allow.
    /// </summary>
    /// <param name="count">The number of images.</param>
    /// <returns>The ceiling of the square root of the count, at most <see cref="MaxColumns"/>.</returns>
    private static int AutomaticColumns(int count)
    {
        var columns = 1;
        while (columns < MaxColumns && (long)columns * columns < count)
        {
            columns++;
        }

        return columns;
    }

    /// <summary>
    ///     Draws a label centered in the strip below a cell image.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="x">The x position of the cell's left edge.</param>
    /// <param name="stripTop">The y position of the top of the label strip.</param>
    /// <param name="label">The label.</param>
    private void DrawLabel(Surface sheet, int x, int stripTop, string label)
    {
        var font = SystemFontCatalog.LoadBundledFallback(serif: false, fixedPitch: false, bold: false, italic: false);
        var placement = PlaceLabel(label, x, stripTop, _layout.CellWidth, _options.Background);
        new RenderCanvas(sheet).DrawText(placement.Text, placement.X, placement.Baseline, TextAlign.Center, font, LabelFontSize, placement.Color);
    }
}
