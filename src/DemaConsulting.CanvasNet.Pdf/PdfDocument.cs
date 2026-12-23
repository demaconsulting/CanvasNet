using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     Provides read-only access to a PDF (Portable Document Format) document: page count, each
///     page's displayed size and rotation, and fully rendered page content.
/// </summary>
/// <remarks>
///     <para>
///         An instance is created by <see cref="Open(System.IO.Stream, string?)"/> or
///         <see cref="Open(string, string?)"/>, which read the entire document exactly once and open it with
///         the <c>DemaConsulting.PdfKit.Core</c> package, or by <see cref="Open(Kit.PdfDocument)"/>, which wraps a PdfKit
///         document the caller has already opened (and still owns) (the page list and the object model are cached for
///         the lifetime of the instance, so <see cref="PageCount"/>/<see cref="GetPageInfo(int)"/>/
///         <see cref="Render(int, int, int, PdfRenderOptions?)"/> are cheap, repeatable operations against
///         the same instance).
///     </para>
///     <para>
///         <strong>Division of labor.</strong> PdfKit parses the file (cross-reference tables and streams,
///         object streams, repair of damaged structure, the page tree, decryption, stream filters and
///         predictors, content streams, and font dictionaries, encodings, <c>ToUnicode</c> and CMaps) and
///         interprets each page's content stream, reporting paths, clips, glyphs, images, shadings and
///         transparency groups as events. This class turns those events into pixels: its own readers decode
///         color spaces, functions, shadings, patterns and image samples (<c>DCTDecode</c> via
///         <see cref="Codecs.JpegCodec"/>, <c>JPXDecode</c> via <see cref="Codecs.Jpeg2000Codec"/>,
///         <c>CCITTFaxDecode</c> Groups 3 and 4 via <see cref="DecodeCcittFax"/>, <c>JBIG2Decode</c> via
///         <see cref="Codecs.Jbig2Codec"/>, and raw samples of 1, 2, 4, 8 or
///         16 bits per component), glyph outlines come from the embedded font program, and the rasterizer
///         composites everything through the current transformation matrix with clipping, opacity, blend
///         modes and soft masks.
///     </para>
///     <para>
///         <strong>Leniency.</strong> A document is rendered as well as it can be rather than refused:
///         PdfKit repairs a damaged cross-reference table or page tree, decodes damaged filter data as far as
///         it goes, and tolerates malformed content (a bad operand, an unknown operator, a missing resource,
///         an unbalanced <c>Q</c>), a malformed or unsupported font (a substitute font is used), and a
///         self-referencing form (skipped); none of these throws. This class is just as lenient about data its
///         own readers cannot handle: the single object concerned is left out and the rest of the page is still
///         painted. An image, shading or pattern fill that cannot be read is not drawn; text in an embedded
///         font program that cannot be loaded (or a symbolic font that is not embedded) is not drawn; a color space that
///         cannot be read is replaced by the device space with the same number of components (gray, RGB or CMYK) or,
///         when there is none, paints nothing; and a soft mask that cannot be read (an image's <c>/SMask</c>, or an
///         <c>ExtGState</c> soft mask) is ignored, so the content is painted as if no mask were set. Each such object
///         is noted internally (<c>RenderNotes</c>; <see cref="PdfImageSource"/> reports the notes as diagnostics),
///         because the public <c>Render</c> methods have no diagnostics channel. Exactly five cases fail closed
///         instead: a wrong or missing password; an exhausted resource limit or budget (the document object model, a
///         content stream's operation, glyph, image, shading or path-segment counts, nesting or decoded-size limits, a
///         decompression bound), which bounds the whole render and is never skipped object by object; a file PdfKit
///         cannot open at all (no <c>%PDF-</c> header, or no catalog even after repair); a document with no usable
///         pages; and a page index that does not exist.
///     </para>
///     <para>
///         <strong>Page size.</strong> A page is displayed the way viewers show it: its size is that of its
///         crop box (<c>/CropBox</c>, clipped to the <c>/MediaBox</c>; the media box when there is no crop
///         box), swapped for a rotation of 90 or 270 degrees, and <see cref="Render(int, int, int, PdfRenderOptions?)"/>
///         clips content to the crop box. <c>/UserUnit</c> is not applied: sizes are in default user space units
///         (1/72 inch). A <c>/MediaBox</c> that is missing, is not a rectangle of four numbers, is empty (no
///         width or no height), or has a coordinate beyond one million points is replaced by US Letter (<c>[0 0 612 792]</c>), as other readers do, and the crop
///         box rule then applies to that: a crop box that is empty or does not overlap the media box is ignored.
///     </para>
///     <para>
///         <strong>Page output size.</strong> <see cref="Render(int, float, PdfRenderOptions?)"/> draws a page larger
///         than <see cref="Surface.MaxDimension"/> pixels at the requested resolution smaller instead of failing: the
///         scale is reduced uniformly so that the longer side fits, and the aspect ratio is kept. The size of the
///         returned surface shows the scale that was used. <see cref="Render(int, int, int, PdfRenderOptions?)"/>
///         takes the pixel size exactly as given and rejects one outside 1 to <see cref="Surface.MaxDimension"/>.
///     </para>
///     <para>
///         <strong>Encryption:</strong> documents protected by the PDF <c>/Filter /Standard</c> security handler
///         (RC4 40/128-bit, AES-128, and AES-256 with the R5 or R6 key derivation) are decrypted by PdfKit.
///         An empty password (the default, or <see cref="string.Empty"/>) opens a document whose user password
///         is empty (the common case of a document that is merely permission-restricted) as well as one whose
///         <em>owner</em> password is empty. A real password is tried as the user password and as the owner
///         password. A missing or wrong password, and any other unsupported encryption (a non-<c>/Standard</c>
///         security handler such as <c>/Adobe.PubSec</c>, an unsupported revision or crypt filter), fail closed with
///         <see cref="UnsupportedImageFeatureException"/>.
///     </para>
///     <para>
///         <strong>Text</strong> is drawn from the embedded font program of every simple (<c>TrueType</c>,
///         <c>Type1</c>, <c>MMType1</c>), composite (<c>Type0</c> with any predefined or embedded CMap and a
///         <c>CIDFontType0</c> or <c>CIDFontType2</c> descendant) font, with PdfKit's encodings, glyph names and
///         widths; procedure-painted <c>Type3</c> glyphs are interpreted as nested content, in every text-rendering
///         mode. A font with no embedded program is substituted automatically with a matching system font or a font of
///         the standard DemaConsulting.Fonts chain (the installed fonts are searched by family name and style, then Liberation
///         Sans/Serif/Mono, with Noto Sans, Noto Sans Math and Noto Sans Symbols for <c>Symbol</c> and <c>ZapfDingbats</c>); this is fully automatic and
///         reports no diagnostics.
///     </para>
///     <para>
///         <strong>Graphics.</strong> Paths with fill, stroke, dashes and clipping; device, CIE-based,
///         <c>ICCBased</c>, <c>Indexed</c>, <c>Separation</c>, <c>DeviceN</c> and <c>Pattern</c> color spaces; axial,
///         radial and mesh shadings (<c>/ShadingType</c> 2 to 7, driven by <c>/FunctionType</c> 0, 2, 3 or 4
///         functions); tiling patterns; image XObjects and inline images; Form XObjects; transparency groups (rendered as isolated,
///         non-knockout groups, blended in device RGB); constant opacity, blend modes and luminosity or alpha soft
///         masks. Documented scope boundaries: function-based shadings (<c>/ShadingType</c> 1) and knockout groups.
///         A page with no <c>/Contents</c> still
///         renders a <see cref="Surface"/> cleared to <see cref="PdfRenderOptions.BackgroundColor"/> (opaque white by
///         default).
///     </para>
///     <para>
///         <strong>Thread safety</strong>: a <see cref="PdfDocument"/> instance is <em>not</em>
///         thread-safe. <see cref="Render(int, int, int, PdfRenderOptions?)"/> and every other
///         public member lazily populate and read shared per-instance caches (resolved objects,
///         fonts) without synchronization, so calling any of
///         them concurrently from multiple threads on the <em>same</em> instance is unsupported
///         and may corrupt those caches or throw. Open one <see cref="PdfDocument"/> instance per
///         thread when concurrent access is needed, or otherwise synchronize all calls to a
///         single shared instance externally.
///     </para>
/// </remarks>
public sealed partial class PdfDocument : IDisposable
{
    /// <summary>
    ///     Every page's pre-resolved, rotation-adjusted <see cref="PdfPageInfo"/>, in document
    ///     order, computed once during construction by <see cref="BuildPageList"/>.
    /// </summary>
    private readonly List<PdfPageInfo> _pages;

    /// <summary>
    ///     Every page's crop box (clipped to the media box) as its lower-left corner and extent in default
    ///     user space, in document order, filled in lock-step with <see cref="_pages"/>.
    /// </summary>
    private readonly List<(double X0, double Y0, double Width, double Height)> _pageBoxes = [];

    /// <summary>
    ///     Set once <see cref="Dispose"/> has been called; every other public member checks this
    ///     flag first via <see cref="ObjectDisposedException"/>'s <c>ThrowIf</c> helper and
    ///     rejects further use once it is <see langword="true"/>.
    /// </summary>
    private bool _disposed;

    /// <summary>
    ///     Opens and parses a PDF document from a stream.
    /// </summary>
    /// <param name="stream">
    ///     The stream to read the document from. The entire stream is read into an in-memory
    ///     buffer; this method does not take ownership of, and never disposes or closes,
    ///     <paramref name="stream"/>.
    /// </param>
    /// <param name="password">
    ///     An optional password to authenticate an encrypted document with. When <see langword="null"/> or
    ///     empty, the document opens when the empty password authenticates as either the user password or the
    ///     owner password. When non-empty, it is tried as the user password and as the owner password. Ignored
    ///     entirely when the document is not encrypted.
    /// </param>
    /// <returns>A new <see cref="PdfDocument"/> instance representing the parsed document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="System.IO.InvalidDataException">
    ///     Thrown when PdfKit cannot open the data at all (no <c>%PDF-</c> header, or no catalog even after
    ///     repair), when a document resource limit is exhausted, or when the document has no usable page. A document
    ///     with no usable page (a valid PDF whose page tree lists no reachable page) is told apart from the other
    ///     failures without parsing the message: the exception's <see cref="Exception.Data"/> entry <c>"Code"</c> is the
    ///     stable code <c>pdf-no-pages</c>. Damaged structure PdfKit can repair does not throw.
    /// </exception>
    /// <exception cref="UnsupportedImageFeatureException">
    ///     Thrown when the document is encrypted and the password is missing
    ///     (<c>pdf-encrypted-password-required</c>) or wrong (<c>pdf-encrypted-incorrect-password</c>), or when
    ///     its encryption is unsupported (<c>pdf-unsupported</c>; for example a non-<c>/Standard</c> security
    ///     handler, an unsupported revision, or a crypt filter PdfKit does not support).
    /// </exception>
    public static PdfDocument Open(Stream stream, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(stream);

        using var buffered = new MemoryStream();
        stream.CopyTo(buffered);
        var bytes = buffered.ToArray();

        Kit.PdfDocument kit;
        try
        {
            kit = Kit.PdfDocument.Open(bytes, string.IsNullOrEmpty(password) ? null : password);
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitException(ex);
        }

        try
        {
            return new PdfDocument(kit);
        }
        catch
        {
            kit.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Opens and parses a PDF document from a file path.
    /// </summary>
    /// <param name="path">The path of the PDF file to read.</param>
    /// <param name="password">
    ///     An optional password to authenticate an encrypted document with. See
    ///     <see cref="Open(Stream, string?)"/> for the empty-password and owner-password rules.
    /// </param>
    /// <returns>A new <see cref="PdfDocument"/> instance representing the parsed document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="path"/> is empty or consists only of white space.
    /// </exception>
    /// <exception cref="System.IO.InvalidDataException">
    ///     Thrown for the same reasons as <see cref="Open(Stream, string?)"/>.
    /// </exception>
    /// <exception cref="UnsupportedImageFeatureException">
    ///     Thrown for the same reasons as <see cref="Open(Stream, string?)"/>.
    /// </exception>
    /// <remarks>
    ///     File-system exceptions (for example <see cref="FileNotFoundException"/>,
    ///     <see cref="DirectoryNotFoundException"/>, <see cref="UnauthorizedAccessException"/>, or
    ///     <see cref="IOException"/>) raised while opening <paramref name="path"/> propagate
    ///     uncaught to the caller.
    /// </remarks>
    public static PdfDocument Open(string path, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Path must not be empty.", nameof(path));
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read);
        return Open(stream, password);
    }

    /// <summary>
    ///     Wraps a PdfKit document that is already open, so pages can be rendered from it without parsing the file a
    ///     second time and without the two views of the file ever disagreeing about whether it is readable or how many
    ///     pages it has.
    /// </summary>
    /// <param name="document">
    ///     The open PdfKit document. <strong>It is not owned by the returned instance</strong>: <see cref="Dispose"/> never
    ///     disposes it, and the caller must keep it open for as long as the returned instance is used and dispose it
    ///     itself. The page list (count, sizes, rotations) is read once, now; pages added to or removed from
    ///     <paramref name="document"/> afterwards are not reflected.
    /// </param>
    /// <returns>A new <see cref="PdfDocument"/> that renders the pages of <paramref name="document"/>.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Page numbering.</strong> Page indices are zero-based, exactly as in the rest of this class
    ///         (<see cref="GetPageInfo(int)"/>, <see cref="Render(int, int, int, PdfRenderOptions?)"/>), and index
    ///         <c>i</c> is PdfKit's page <c>document.Pages[i]</c>. The page list is in the document's page order.
    ///     </para>
    ///     <para>
    ///         The returned instance keeps its own caches of bridged objects and decoded fonts, and, like every
    ///         <see cref="PdfDocument"/>, is not thread-safe. PdfKit's rule applies to the wrapped document as well: one
    ///         thread at a time may use it, so do not use <paramref name="document"/> (or another wrapper of it) while a
    ///         render is running. Rendering reads the document and does not modify it.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when <paramref name="document"/> has been disposed.</exception>
    /// <exception cref="System.IO.InvalidDataException">
    ///     Thrown when the document has no usable page (with <c>Data["Code"]</c> <c>pdf-no-pages</c>, see
    ///     <see cref="Open(Stream, string?)"/>), or PdfKit cannot build its page list.
    /// </exception>
    public static PdfDocument Open(Kit.PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new PdfDocument(document, ownsKit: false);
    }

    /// <summary>
    ///     Gets the total number of pages in the document.
    /// </summary>
    /// <exception cref="ObjectDisposedException">Thrown when this document has been disposed.</exception>
    public int PageCount
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _pages.Count;
        }
    }

    /// <summary>
    ///     Gets the specified page's displayed (crop-box-based, rotation-adjusted) size and effective rotation.
    /// </summary>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <returns>The page's <see cref="PdfPageInfo"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="pageIndex"/> is negative or greater than or equal to
    ///     <see cref="PageCount"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">Thrown when this document has been disposed.</exception>
    public PdfPageInfo GetPageInfo(int pageIndex)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (pageIndex < 0 || pageIndex >= _pages.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), pageIndex, "Page index is out of range.");
        }

        return _pages[pageIndex];
    }

    /// <summary>
    ///     Renders the specified page into a new <see cref="Surface"/> of the given dimensions, stretching the
    ///     page's displayed area (its crop box, rotated) to the whole surface and executing the page's content
    ///     (see the <see cref="PdfDocument"/> class remarks for what is drawn and for the leniency and
    ///     fail-closed rules).
    /// </summary>
    /// <param name="pageIndex">The zero-based index of the page to render.</param>
    /// <param name="width">The width of the rendered surface, in pixels.</param>
    /// <param name="height">The height of the rendered surface, in pixels.</param>
    /// <param name="options">
    ///     Optional page-rendering configuration. When <see langword="null"/> (the default),
    ///     <see cref="PdfRenderOptions.Default"/> is used, which clears the surface to opaque
    ///     white before the page's content is painted.
    /// </param>
    /// <returns>
    ///     A new <see cref="Surface"/> of the requested <paramref name="width"/> x
    ///     <paramref name="height"/>, painted with the page's content. The surface is first
    ///     cleared to <paramref name="options"/>'s
    ///     <see cref="PdfRenderOptions.BackgroundColor"/> (opaque white by default), so a page
    ///     with no <c>/Contents</c> renders as a surface filled with that color. Pass
    ///     <c>new PdfRenderOptions { BackgroundColor = new Rgba32(0, 0, 0, 0) }</c> for a fully transparent
    ///     background.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="pageIndex"/> is negative or greater than or equal to
    ///     <see cref="PageCount"/>, or when <paramref name="width"/> or <paramref name="height"/> is less than 1 or
    ///     greater than <see cref="Surface.MaxDimension"/> (the exception names the argument and the limit).
    /// </exception>
    /// <exception cref="System.IO.InvalidDataException">
    ///     Thrown when a content resource limit is exhausted (more operations, glyphs, images, shadings or path
    ///     segments than the interpreter allows across the page and its nested content, graphics states, forms or
    ///     soft masks nested too deeply, or a stream that decodes beyond the decoded-size bound), or when PdfKit
    ///     cannot interpret the page at all. For an exhausted limit the <see cref="Exception.InnerException"/> is a
    ///     <see cref="PdfRenderLimitException"/> (with <see cref="PdfRenderLimitException.Code"/>
    ///     <c>pdf-render-limit-exceeded</c>), which lets a caller tell a spent limit from a document that cannot be
    ///     read. Malformed content that PdfKit tolerates, and an object this class's
    ///     own readers cannot read (an image, font, color space, function, shading, pattern or soft mask), do not
    ///     throw: that object is skipped and the rest of the page is painted (see the class remarks).
    /// </exception>
    /// <exception cref="ObjectDisposedException">Thrown when this document has been disposed.</exception>
    public Surface Render(int pageIndex, int width, int height, PdfRenderOptions? options = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (pageIndex < 0 || pageIndex >= _pages.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), pageIndex, "Page index is out of range.");
        }

        // An explicit size is the caller's choice, so a size the surface cannot have is rejected here, naming the
        // argument and the limit, before anything is allocated
        if (width < 1 || width > Surface.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, $"The width must be between 1 and {Surface.MaxDimension} pixels.");
        }

        if (height < 1 || height > Surface.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, $"The height must be between 1 and {Surface.MaxDimension} pixels.");
        }

        // The surface is owned by this method until it is returned; content execution can throw
        // (an exhausted resource limit), so a failure after allocation must release the surface
        // before the exception propagates
        var surface = new Surface(width, height);
        try
        {
            surface.Clear((options ?? PdfRenderOptions.Default).BackgroundColor);
            var (x0, y0, boxWidth, boxHeight) = _pageBoxes[pageIndex];
            var baseCtm = BuildBaseCtm(x0, y0, boxWidth, boxHeight, _pages[pageIndex].Rotation, width, height);
            ExecutePage(pageIndex, surface, baseCtm);
            return surface;
        }
        catch (PdfRenderLimitException ex)
        {
            // The marker type only tells the skip sites that this failure is a spent limit; the caller gets the
            // plain, documented InvalidDataException
            surface.Dispose();
            throw new InvalidDataException(ex.Message, ex);
        }
        catch
        {
            surface.Dispose();
            throw;
        }
        finally
        {
            // The per-render target is never kept by the document: neither a returned surface (now
            // owned by the caller) nor a failed, disposed one stays reachable through this instance
            _surface = null!;
            DisposeLayerPool();
        }
    }

    /// <summary>
    ///     Renders the specified page at a given resolution, preserving the page's own aspect
    ///     ratio.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A convenience wrapper over <see cref="Render(int, int, int, PdfRenderOptions?)"/> for the common case of
    ///         wanting undistorted, uniformly-scaled output. The size of the surface is exactly this: with
    ///         <c>W</c> and <c>H</c> the rotation-adjusted <see cref="PdfPageInfo.Width"/> and
    ///         <see cref="PdfPageInfo.Height"/> (in points, 1/72 inch) read via <see cref="GetPageInfo"/>, and
    ///         <c>M</c> = <see cref="Surface.MaxDimension"/>, let <c>w = W * dpi / 72</c>, <c>h = H * dpi / 72</c> and
    ///         <c>longest = max(w, h)</c>. When <c>longest &gt; M</c>, both are multiplied by <c>M / longest</c>, so the
    ///         longer side is exactly <c>M</c> pixels and the aspect ratio is kept. The final size is
    ///         <c>width = clamp(round(w), 1, M)</c> and <c>height = clamp(round(h), 1, M)</c>, where <c>round</c> rounds
    ///         to the nearest integer and a half rounds away from zero. A side is therefore never less than one pixel
    ///         (a very thin page gets a one-pixel short side). The dimensions of the returned surface show the scale
    ///         that was actually used; a page too large for the resolution never throws.
    ///     </para>
    ///     <para>
    ///         Callers needing independent X/Y scaling (for example, non-square pixels, or a specific pixel size
    ///         regardless of aspect ratio) should call <see cref="Render(int, int, int, PdfRenderOptions?)"/>
    ///         directly instead.
    ///     </para>
    /// </remarks>
    /// <param name="pageIndex">The zero-based index of the page to render.</param>
    /// <param name="dpi">The resolution to render at, in dots (pixels) per inch.</param>
    /// <param name="options">
    ///     Optional page-rendering configuration, forwarded unchanged to
    ///     <see cref="Render(int, int, int, PdfRenderOptions?)"/>. When <see langword="null"/>
    ///     (the default), <see cref="PdfRenderOptions.Default"/> is used, which clears the
    ///     surface to opaque white before the page's content is painted.
    /// </param>
    /// <returns>
    ///     A new <see cref="Surface"/> sized to the page's aspect ratio at <paramref name="dpi"/>,
    ///     painted with the page's content. The surface is first
    ///     cleared to <paramref name="options"/>'s <see cref="PdfRenderOptions.BackgroundColor"/>
    ///     (opaque white by default) - see
    ///     <see cref="Render(int, int, int, PdfRenderOptions?)"/> for details.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="pageIndex"/> is negative or greater than or equal to
    ///     <see cref="PageCount"/>, or when <paramref name="dpi"/> is not a positive, finite number. A page too large
    ///     for the resolution never throws: see the remarks.
    /// </exception>
    /// <exception cref="System.IO.InvalidDataException">
    ///     See <see cref="Render(int, int, int, PdfRenderOptions?)"/>: a spent resource limit is an
    ///     <see cref="System.IO.InvalidDataException"/> whose inner exception is a <see cref="PdfRenderLimitException"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">Thrown when this document has been disposed.</exception>
    public Surface Render(int pageIndex, float dpi, PdfRenderOptions? options = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!float.IsFinite(dpi) || dpi <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), dpi, "DPI must be a positive, finite number.");
        }

        var info = GetPageInfo(pageIndex);
        var scale = dpi / 72.0;
        var widthPixels = info.Width * scale;
        var heightPixels = info.Height * scale;

        // A page larger than the surface can be at this resolution is drawn smaller: both sides shrink by the same
        // factor, so the longer one fits and the aspect ratio is kept
        var longest = Math.Max(widthPixels, heightPixels);
        if (longest > Surface.MaxDimension)
        {
            var fit = Surface.MaxDimension / longest;
            widthPixels *= fit;
            heightPixels *= fit;
        }

        // A very thin page would round a side to nothing; the surface needs at least one pixel on each side
        var width = (int)Math.Clamp(Math.Round(widthPixels, MidpointRounding.AwayFromZero), 1, Surface.MaxDimension);
        var height = (int)Math.Clamp(Math.Round(heightPixels, MidpointRounding.AwayFromZero), 1, Surface.MaxDimension);
        return Render(pageIndex, width, height, options);
    }

    /// <summary>
    ///     Releases the resources held by this <see cref="PdfDocument"/>.
    /// </summary>
    /// <remarks>
    ///     Idempotent: calling this method more than once has no additional effect. After this
    ///     method has been called, every other public member throws
    ///     <see cref="ObjectDisposedException"/>. Disposing releases the underlying PdfKit document (unless this instance
    ///     wraps one the caller supplied to <see cref="Open(Kit.PdfDocument)"/>, which the caller still owns and which stays
    ///     open) and drops
    ///     the PdfKit caches and bridged object graphs (decoded fonts, resolved objects) and the pooled layers,
    ///     so nothing of the document stays reachable from this instance.
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (_ownsKit)
            {
                _kit.Dispose();
            }
        }
        finally
        {
            ReleaseKitCaches();
            DisposeLayerPool();
            _pageBoxes.Clear();
            _pages.Clear();
            ContentIssues.Clear();
            _renderNotes.Clear();
            _resources = null;
            _gs = null!;
            _surface = null!;
        }
    }
}
