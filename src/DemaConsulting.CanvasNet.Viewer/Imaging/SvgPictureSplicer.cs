using System.Numerics;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     Where a picture is placed in the drawing: the box of the <c>image</c> element it replaces, in user units.
/// </summary>
/// <param name="X">The <c>x</c> of the box.</param>
/// <param name="Y">The <c>y</c> of the box.</param>
/// <param name="Width">The <c>width</c> of the box; more than zero.</param>
/// <param name="Height">The <c>height</c> of the box; more than zero.</param>
internal readonly record struct SpliceBox(double X, double Y, double Width, double Height);

/// <summary>
///     The reason a picture cannot be spliced into a drawing: its SVG is not usable as a picture placed in a box.
/// </summary>
internal sealed class SpliceException : FormatException
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SpliceException"/> class.
    /// </summary>
    /// <param name="message">Why the picture cannot be spliced.</param>
    public SpliceException(string message)
        : base(message)
    {
    }
}

/// <summary>
///     Splices the typed SVG model of a picture into the typed model of a drawing in place of the <c>image</c> element that
///     linked it, so the drawing stays one SVG made of vector graphics.
/// </summary>
/// <remarks>
///     <para>
///         <b>What is built.</b> The <c>image</c> element becomes a group that carries over what is not about the picture
///         itself (its id, classes, transform, opacity, clip path, mask, filter, conditions, and title), and holds a
///         <c>clipPath</c> of the placement and a group that clips to it and maps the <c>viewBox</c> of the picture onto the
///         box of the <c>image</c> element with one transform, as an SVG reader places the picture: the root
///         <c>preserveAspectRatio</c> of the picture fits its <c>viewBox</c> into its <c>width</c> and <c>height</c>, and the
///         one of the <c>image</c> element (<c>xMidYMid meet</c> when it has none) fits that into the box. The picture is
///         clipped to the box and to its own viewport, as a picture drawn separately is. Text stays <c>text</c>.
///     </para>
///     <para>
///         <b>Isolation.</b> The typed model holds the resolved, specified values of every element and no style sheet, so a
///         rule of the drawing cannot restyle a spliced picture: the copy has no rule to match it. What a picture inherits
///         from the drawing around it is the one thing left: the group that holds the picture states every inherited
///         property as the picture would have it as a separate document (and the picture's own root values after them), so a
///         <c>fill="none"</c> on an ancestor of the <c>image</c> does not reach it. The classes of the picture are renamed
///         with its ids, so a style sheet that another tool adds to the copy later does not match them either.
///     </para>
///     <para>
///         <b>Placement.</b> The transform of the root of the picture is composed between its <c>viewBox</c> and the
///         placement, and a <c>defer</c> aspect of the <c>image</c> yields to the aspect of the picture's root. A root that
///         states the default aspect explicitly is read as stating none (the model keeps only the value).
///     </para>
///     <para>
///         <b>Nothing outside the document.</b> A picture with a link that is not a fragment or a raster <c>data:</c> URI
///         (an <c>image</c> or <c>feImage</c>), or a paint whose <c>url()</c> names another document, is refused (see
///         <see cref="CheckSelfContained"/>), so the drawing never loads what it was not shown. What the model dropped
///         while it read the picture (a <c>foreignObject</c>, a script, a link of a <c>use</c> to another file) is not in the
///         picture any more, and its loss was reported when the picture was read.
///     </para>
///     <para>
///         <b>Unique ids.</b> Every id of the picture is prefixed, and every reference to one (the paint, clip path, mask,
///         filter, and marker properties; the <c>href</c> of a <c>use</c>, a <c>textPath</c>, a gradient, a pattern, an
///         <c>image</c>, and an <c>feImage</c>; the position bindings) is rewritten the same way, so two pictures and the
///         drawing never share an id, even two copies of the same picture. The prefix is chosen by the caller.
///     </para>
///     <para>
///         The class is stateless and thread-safe; it never changes the models it is given (they are immutable), and it
///         builds no text: the model of the drawing is written once, by the SVG writer.
///     </para>
/// </remarks>
internal static partial class SvgPictureSplicer
{
    /// <summary>
    ///     Splices a picture into the box of an <c>image</c> element.
    /// </summary>
    /// <param name="picture">The typed model of the picture.</param>
    /// <param name="host">The <c>image</c> element that is replaced.</param>
    /// <param name="box">The box of the <c>image</c> element, in user units (see <see cref="TryReadBox"/>).</param>
    /// <param name="idPrefix">The prefix of every id of the picture; it must start with a letter and be unique in the drawing.</param>
    /// <returns>The group that replaces the <c>image</c> element.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="SpliceException">Thrown when the picture cannot be placed: it has no size, or sizes it in units that need a context (a percentage).</exception>
    public static SvgGroup Splice(SvgDocument picture, SvgImage host, SpliceBox box, string idPrefix)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrEmpty(idPrefix);
        if (!(box.Width > 0) || !(box.Height > 0) || !double.IsFinite(box.X) || !double.IsFinite(box.Y) || !double.IsFinite(box.Width)
            || !double.IsFinite(box.Height))
        {
            throw new SpliceException("the placement box has no usable size");
        }

        var root = picture.Root;
        var mapping = Map(root, box, host);

        // The content of the root, with its ids and references prefixed (a tombstone of something the model dropped is not written)
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var mapper = new IdMapper(idPrefix, ids);
        var content = root.Children.Where(child => child is not SvgOpaqueElement).Select(mapper.Rewrite).ToArray();
        if (root.Id is { Length: > 0 } rootId)
        {
            ids.Add(idPrefix + rootId);
        }

        // The id of the clip path is one the picture does not use
        var clipId = idPrefix + "clip";
        var suffix = 0;
        while (ids.Contains(clipId))
        {
            suffix++;
            clipId = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{idPrefix}clip{suffix}");
        }

        var clip = new SvgClipPath
        {
            Id = clipId,
            Children = new EquatableArray<SvgNode>(
            [
                new SvgRect
                {
                    X = Length(mapping.Clip.X),
                    Y = Length(mapping.Clip.Y),
                    Width = Length(mapping.Clip.Width),
                    Height = Length(mapping.Clip.Height)
                }
            ])
        };
        var inner = new SvgGroup
        {
            Id = root.Id is { Length: > 0 } ? idPrefix + root.Id : null,
            Class = mapper.Classes(root.Class),
            Style = PinnedStyle(root.Style),
            Transform = mapping.Transform,
            Space = root.Space,
            Extras = Describe(root.Extras),
            Children = new EquatableArray<SvgNode>(content)
        };
        var clipped = new SvgGroup
        {
            Style = new SvgStyle { ClipPath = SvgValue<SvgRef<SvgClipPath>>.Of(new SvgRef<SvgClipPath>(clipId)) },
            Children = new EquatableArray<SvgNode>([inner])
        };

        // The group carries over what is not about the picture itself: the placement, and what applies to what is drawn
        return new SvgGroup
        {
            Id = host.Id,
            Class = host.Class,
            Style = host.Style with { ImageRendering = default },
            Transform = host.Transform,
            Space = host.Space,
            Extras = Describe(host.Extras, keepConditions: true),
            Children = new EquatableArray<SvgNode>([clip, clipped])
        };
    }

    /// <summary>
    ///     Checks that a picture can be spliced into some box: its size is known and usable, and it refers to nothing outside
    ///     its own document.
    /// </summary>
    /// <param name="picture">The typed model of the picture.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="picture"/> is <see langword="null"/>.</exception>
    /// <exception cref="SpliceException">Thrown when the picture cannot be placed, for the reasons of <see cref="Splice"/>, or refers to something outside its document (<see cref="CheckSelfContained"/>).</exception>
    public static void Validate(SvgDocument picture)
    {
        ValidateSize(picture);
        CheckSelfContained(picture);
    }

    /// <summary>
    ///     Checks that a picture can be spliced into some box: its size is known and usable.
    /// </summary>
    /// <param name="picture">The typed model of the picture.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="picture"/> is <see langword="null"/>.</exception>
    /// <exception cref="SpliceException">Thrown when the picture cannot be placed, for the reasons of <see cref="Splice"/>.</exception>
    public static void ValidateSize(SvgDocument picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        _ = Map(picture.Root, new SpliceBox(0, 0, 100, 100), new SvgImage());
    }

    /// <summary>
    ///     Reads the box an <c>image</c> element places its picture in.
    /// </summary>
    /// <param name="image">The element.</param>
    /// <param name="box">The box in user units.</param>
    /// <returns>
    ///     <see langword="true"/> when the element gives its box as numbers; <see langword="false"/> for a missing or zero
    ///     <c>width</c> or <c>height</c>, a percentage, and a length relative to the font. The lengths <c>x</c>, <c>y</c>,
    ///     <c>width</c>, and <c>height</c> may have the absolute units of CSS.
    /// </returns>
    public static bool TryReadBox(SvgImage image, out SpliceBox box)
    {
        ArgumentNullException.ThrowIfNull(image);
        box = default;
        if (!TryResolve(image.X, out var x) || !TryResolve(image.Y, out var y)
            || image.Width is not { } widthLength || !TryResolve(widthLength, out var width)
            || image.Height is not { } heightLength || !TryResolve(heightLength, out var height)
            || !(width > 0) || !(height > 0))
        {
            return false;
        }

        box = new SpliceBox(x, y, width, height);
        return true;
    }

    /// <summary>
    ///     Reads a length in user units.
    /// </summary>
    /// <param name="length">The length.</param>
    /// <param name="pixels">The length in user units.</param>
    /// <returns>
    ///     <see langword="true"/> for a finite number with no unit or <c>px</c>, <c>pt</c>, <c>pc</c>, <c>in</c>, <c>cm</c>,
    ///     <c>mm</c>, or <c>Q</c>; <see langword="false"/> for a percentage, a font-relative unit, an expression, and anything
    ///     else.
    /// </returns>
    internal static bool TryResolve(SvgLength length, out double pixels)
    {
        pixels = 0;
        var factor = length.Unit switch
        {
            SvgUnit.None or SvgUnit.Px => 1.0,
            SvgUnit.Pt => 4.0 / 3,
            SvgUnit.Pc => 16.0,
            SvgUnit.In => 96.0,
            SvgUnit.Cm => 96.0 / 2.54,
            SvgUnit.Mm => 96.0 / 25.4,
            SvgUnit.Q => 96.0 / 101.6,
            _ => double.NaN
        };
        if (length.Expression is not null || double.IsNaN(factor))
        {
            return false;
        }

        var number = length.Literal ?? length.Value;
        if (!double.IsFinite(number))
        {
            return false;
        }

        pixels = number * factor;
        return true;
    }

    /// <summary>
    ///     The placement of a picture: the transform of its content and the region that is visible.
    /// </summary>
    /// <param name="Transform">The transform of the group of the content, or <see langword="null"/> for the identity.</param>
    /// <param name="Clip">The clip rectangle in the user space of the <c>image</c> element.</param>
    private sealed record Mapping(Matrix3x2? Transform, SpliceBox Clip);

    /// <summary>
    ///     Computes how a picture is placed in a box.
    /// </summary>
    /// <param name="root">The root of the picture.</param>
    /// <param name="box">The box of the <c>image</c> element.</param>
    /// <param name="host">The <c>image</c> element, whose aspect ratio (and <c>defer</c>) fits the picture into the box.</param>
    /// <returns>The placement.</returns>
    /// <exception cref="SpliceException">Thrown when the picture has no size or one that needs a context.</exception>
    private static Mapping Map(SvgRoot root, SpliceBox box, SvgImage host)
    {
        // The viewBox is the picture's own coordinate system; without one the picture is as large as its width and height
        double? declaredWidth = null, declaredHeight = null;
        if (root.Width is { } widthLength)
        {
            declaredWidth = TryResolve(widthLength, out var w)
                ? w
                : throw new SpliceException($"the width '{SvgValueFormatter.Length(widthLength)}' of the picture needs a context to be resolved");
        }

        if (root.Height is { } heightLength)
        {
            declaredHeight = TryResolve(heightLength, out var h)
                ? h
                : throw new SpliceException($"the height '{SvgValueFormatter.Length(heightLength)}' of the picture needs a context to be resolved");
        }

        double vbX = 0, vbY = 0, vbW, vbH;
        if (root.ViewBox is { } viewBox)
        {
            (vbX, vbY, vbW, vbH) = (viewBox.X, viewBox.Y, viewBox.Width, viewBox.Height);
            if (!(vbW > 0) || !(vbH > 0) || !double.IsFinite(vbX + vbY + vbW + vbH))
            {
                throw new SpliceException("the viewBox of the picture is not usable");
            }
        }
        else if (declaredWidth is > 0 && declaredHeight is > 0)
        {
            vbW = declaredWidth.Value;
            vbH = declaredHeight.Value;
        }
        else
        {
            throw new SpliceException("the picture has neither a viewBox nor a width and a height");
        }

        // The viewport of the picture: its width and height, or the size of its viewBox when it gives one side or none
        var viewportWidth = declaredWidth ?? (declaredHeight is { } dh ? dh * vbW / vbH : vbW);
        var viewportHeight = declaredHeight ?? (declaredWidth is { } dw ? dw * vbH / vbW : vbH);
        if (!(viewportWidth > 0) || !(viewportHeight > 0) || !double.IsFinite(viewportWidth + viewportHeight))
        {
            throw new SpliceException("the picture has no usable size");
        }

        // Step 1: the viewBox into the viewport of the picture; step 2: the viewport into the box of the image element. A
        // preserveAspectRatio of "defer" on the image element yields to the one of the picture's root when it has one
        var first = Fit(vbW, vbH, viewportWidth, viewportHeight, root.AspectRatio);
        var imageAspect = host.DeferAspect && root.AspectRatio != SvgAspectRatio.Default ? root.AspectRatio : host.AspectRatio;
        var second = Fit(viewportWidth, viewportHeight, box.Width, box.Height, imageAspect);

        // The transform of the root (SVG 2) lies between the two: it transforms the viewport the viewBox was fitted into
        if (root.Transform is { } rootTransform && rootTransform != Matrix3x2.Identity)
        {
            // viewBox into the viewport, then the root transform, then the placement; the picture is clipped to the box only
            var inner = Matrix3x2.CreateTranslation((float)-vbX, (float)-vbY) * Matrix3x2.CreateScale((float)first.Sx, (float)first.Sy)
                        * Matrix3x2.CreateTranslation((float)first.Tx, (float)first.Ty);
            var outer = Matrix3x2.CreateScale((float)second.Sx, (float)second.Sy)
                        * Matrix3x2.CreateTranslation((float)(box.X + second.Tx), (float)(box.Y + second.Ty));
            return new Mapping(inner * rootTransform * outer, box);
        }

        // x_box = box.X + second.Tx + second.Sx * (first.Tx + first.Sx * (x - vbX))
        var sx = first.Sx * second.Sx;
        var sy = first.Sy * second.Sy;
        var tx = box.X + second.Tx + (second.Sx * (first.Tx - (first.Sx * vbX)));
        var ty = box.Y + second.Ty + (second.Sy * (first.Ty - (first.Sy * vbY)));

        // What is visible: the viewBox as placed, inside the viewport of the picture, inside the box
        var left = Math.Max(0, first.Tx);
        var top = Math.Max(0, first.Ty);
        var right = Math.Min(viewportWidth, first.Tx + (first.Sx * vbW));
        var bottom = Math.Min(viewportHeight, first.Ty + (first.Sy * vbH));
        var clipLeft = Math.Max(box.X, box.X + second.Tx + (second.Sx * left));
        var clipTop = Math.Max(box.Y, box.Y + second.Ty + (second.Sy * top));
        var clipRight = Math.Min(box.X + box.Width, box.X + second.Tx + (second.Sx * right));
        var clipBottom = Math.Min(box.Y + box.Height, box.Y + second.Ty + (second.Sy * bottom));
        if (!(clipRight > clipLeft) || !(clipBottom > clipTop))
        {
            throw new SpliceException("the picture has no visible area in its box");
        }

        var matrix = new Matrix3x2((float)sx, 0, 0, (float)sy, (float)tx, (float)ty);
        return new Mapping(
            matrix == Matrix3x2.Identity ? null : matrix,
            new SpliceBox(clipLeft, clipTop, clipRight - clipLeft, clipBottom - clipTop));
    }

    /// <summary>
    ///     A fit of a source rectangle into a destination: <c>x' = tx + sx * x</c>.
    /// </summary>
    /// <param name="Sx">The horizontal scale.</param>
    /// <param name="Sy">The vertical scale.</param>
    /// <param name="Tx">The horizontal offset.</param>
    /// <param name="Ty">The vertical offset.</param>
    private readonly record struct FitResult(double Sx, double Sy, double Tx, double Ty);

    /// <summary>
    ///     Fits a rectangle at the origin into a destination by a <c>preserveAspectRatio</c> value.
    /// </summary>
    /// <param name="sourceWidth">The width of the source.</param>
    /// <param name="sourceHeight">The height of the source.</param>
    /// <param name="destinationWidth">The width of the destination.</param>
    /// <param name="destinationHeight">The height of the destination.</param>
    /// <param name="aspect">The <c>preserveAspectRatio</c> value.</param>
    /// <returns>The scales and the offsets that place the source in the destination, whose own origin is at zero.</returns>
    private static FitResult Fit(double sourceWidth, double sourceHeight, double destinationWidth, double destinationHeight, SvgAspectRatio aspect)
    {
        var scaleX = destinationWidth / sourceWidth;
        var scaleY = destinationHeight / sourceHeight;
        if (aspect.Align == SvgAlign.None)
        {
            return new FitResult(scaleX, scaleY, 0, 0);
        }

        var scale = aspect.Slice ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
        var (alignX, alignY) = Alignment(aspect.Align);
        return new FitResult(scale, scale, (destinationWidth - (sourceWidth * scale)) * alignX, (destinationHeight - (sourceHeight * scale)) * alignY);
    }

    /// <summary>
    ///     Gets the share of the room left that an alignment puts before the picture along each axis.
    /// </summary>
    /// <param name="align">The alignment (not <see cref="SvgAlign.None"/>).</param>
    /// <returns>Zero for a minimum alignment, one for a maximum one, and one half for the middle, for x and for y.</returns>
    private static (double X, double Y) Alignment(SvgAlign align)
    {
        return align switch
        {
            SvgAlign.XMinYMin => (0, 0),
            SvgAlign.XMidYMin => (0.5, 0),
            SvgAlign.XMaxYMin => (1, 0),
            SvgAlign.XMinYMid => (0, 0.5),
            SvgAlign.XMaxYMid => (1, 0.5),
            SvgAlign.XMinYMax => (0, 1),
            SvgAlign.XMidYMax => (0.5, 1),
            SvgAlign.XMaxYMax => (1, 1),
            _ => (0.5, 0.5)
        };
    }

    /// <summary>
    ///     Makes a length in user units from a number.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The length, rounded to nine decimals as the text of a transform was.</returns>
    private static SvgLength Length(double value) => SvgLength.User((float)Math.Round(value, 9));

    /// <summary>
    ///     Keeps the title and description of an element, and (for the element that is replaced) its conditions.
    /// </summary>
    /// <param name="extras">The extras of the element, or <see langword="null"/>.</param>
    /// <param name="keepConditions">Whether the conditional-processing attributes are kept.</param>
    /// <returns>The extras without the position bindings, the deferred fault, and the tag, or <see langword="null"/> when nothing is left.</returns>
    private static SvgExtras? Describe(SvgExtras? extras, bool keepConditions = false)
    {
        if (extras is null)
        {
            return null;
        }

        var conditions = keepConditions ? extras.Conditions : null;
        return extras.Title is null && extras.Desc is null && conditions is null
            ? null
            : new SvgExtras(extras.Title, extras.Desc, conditions);
    }
}
