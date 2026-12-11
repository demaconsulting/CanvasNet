using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Geometry;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The PDF blend modes (ISO 32000-1 &#xA7;11.3.5): the separable modes, which blend each color
    ///     channel on its own, followed by the non-separable modes, which blend hue, saturation, and
    ///     luminosity of the whole color.
    /// </summary>
    private enum PdfBlendMode
    {
        /// <summary>The source color replaces the backdrop color (also <c>Compatible</c>).</summary>
        Normal,

        /// <summary>Multiplies backdrop and source (separable).</summary>
        Multiply,

        /// <summary>Multiplies the complements and complements the result (separable).</summary>
        Screen,

        /// <summary>Multiplies or screens depending on the backdrop (separable).</summary>
        Overlay,

        /// <summary>Selects the darker of backdrop and source (separable).</summary>
        Darken,

        /// <summary>Selects the lighter of backdrop and source (separable).</summary>
        Lighten,

        /// <summary>Brightens the backdrop to reflect the source (separable).</summary>
        ColorDodge,

        /// <summary>Darkens the backdrop to reflect the source (separable).</summary>
        ColorBurn,

        /// <summary>Multiplies or screens depending on the source (separable).</summary>
        HardLight,

        /// <summary>Darkens or lightens depending on the source, softly (separable).</summary>
        SoftLight,

        /// <summary>The absolute difference of backdrop and source (separable).</summary>
        Difference,

        /// <summary>A lower-contrast variant of <see cref="Difference"/> (separable).</summary>
        Exclusion,

        /// <summary>Hue of the source with saturation and luminosity of the backdrop (non-separable).</summary>
        Hue,

        /// <summary>Saturation of the source with hue and luminosity of the backdrop (non-separable).</summary>
        Saturation,

        /// <summary>Hue and saturation of the source with luminosity of the backdrop (non-separable).</summary>
        Color,

        /// <summary>Luminosity of the source with hue and saturation of the backdrop (non-separable).</summary>
        Luminosity,
    }

    /// <summary>
    ///     A pixel rectangle on the device surface (inclusive left/top, exclusive right/bottom): the
    ///     only part of a layer that a painted object can touch, so the only part that is composited
    ///     and cleared.
    /// </summary>
    /// <param name="Left">The first column.</param>
    /// <param name="Top">The first row.</param>
    /// <param name="Right">One past the last column.</param>
    /// <param name="Bottom">One past the last row.</param>
    private readonly record struct LayerRegion(int Left, int Top, int Right, int Bottom)
    {
        /// <summary>Gets a value indicating whether the region contains no pixels.</summary>
        internal bool IsEmpty => Right <= Left || Bottom <= Top;
    }

    /// <summary>The extra device pixels around an object's bounds that its layer region covers, absorbing antialiasing and rounding.</summary>
    private const int LayerRegionMargin = 2;

    /// <summary>The most idle scratch layers kept for reuse between painted objects.</summary>
    private const int MaxPooledLayers = 4;

    /// <summary>
    ///     Idle scratch layers (sized like a render target) available to <see cref="PaintBlended"/> and
    ///     group rendering; each is cleared over the region its next renter needs by
    ///     <see cref="RentLayer"/>. Disposed by <see cref="DisposeLayerPool"/> when a render ends.
    /// </summary>
    private readonly List<Surface> _layerPool = [];

    /// <summary>
    ///     Maps a blend-mode name (ISO 32000-1 Table 136) to its mode.
    /// </summary>
    /// <param name="name">The name from the <c>/BM</c> entry.</param>
    /// <returns>The mode, or <see langword="null"/> when the name is not recognized.</returns>
    private static PdfBlendMode? ParseBlendMode(string name) => name switch
    {
        "Normal" or "Compatible" => PdfBlendMode.Normal,
        "Multiply" => PdfBlendMode.Multiply,
        "Screen" => PdfBlendMode.Screen,
        "Overlay" => PdfBlendMode.Overlay,
        "Darken" => PdfBlendMode.Darken,
        "Lighten" => PdfBlendMode.Lighten,
        "ColorDodge" => PdfBlendMode.ColorDodge,
        "ColorBurn" => PdfBlendMode.ColorBurn,
        "HardLight" => PdfBlendMode.HardLight,
        "SoftLight" => PdfBlendMode.SoftLight,
        "Difference" => PdfBlendMode.Difference,
        "Exclusion" => PdfBlendMode.Exclusion,
        "Hue" => PdfBlendMode.Hue,
        "Saturation" => PdfBlendMode.Saturation,
        "Color" => PdfBlendMode.Color,
        "Luminosity" => PdfBlendMode.Luminosity,
        _ => null,
    };

    /// <summary>
    ///     Gets the solid fill color with the constant fill opacity folded into its alpha - only
    ///     valid for a <see cref="PdfBlendMode.Normal"/> blend with no soft mask, where source-over
    ///     compositing of the
    ///     reduced-alpha color is exactly the PDF result; any other mode (or an active soft mask)
    ///     paints the unmodified color
    ///     onto a layer and applies the opacity when compositing the layer.
    /// </summary>
    private Rgba32 SolidFillColor() => _gs.BlendMode == PdfBlendMode.Normal && _gs.SoftMask is null
        ? ScaleColorAlpha(_gs.FillColor, _gs.FillAlpha)
        : _gs.FillColor;

    /// <summary>Gets the solid stroke color, with the stroke opacity folded in under the same rule as <see cref="SolidFillColor"/>.</summary>
    private Rgba32 SolidStrokeColor() => _gs.BlendMode == PdfBlendMode.Normal && _gs.SoftMask is null
        ? ScaleColorAlpha(_gs.StrokeColor, _gs.StrokeAlpha)
        : _gs.StrokeColor;

    /// <summary>Returns <paramref name="color"/> with its alpha multiplied by <paramref name="alpha"/>.</summary>
    private static Rgba32 ScaleColorAlpha(Rgba32 color, float alpha) => alpha >= 1f
        ? color
        : new Rgba32(color.R, color.G, color.B, (byte)Math.Round(color.A * alpha, MidpointRounding.AwayFromZero));

    /// <summary>
    ///     Runs <paramref name="paint"/>, which draws one object onto <see cref="_surface"/>,
    ///     honoring the current blend mode and the constant opacity <paramref name="alpha"/>.
    /// </summary>
    /// <param name="alpha">The constant opacity (<c>/ca</c> or <c>/CA</c>) that applies to this object.</param>
    /// <param name="solidColor">
    ///     <see langword="true"/> when the object is a single solid color that <paramref name="paint"/>
    ///     takes from <see cref="SolidFillColor"/>/<see cref="SolidStrokeColor"/>, which already
    ///     carry the opacity for the Normal blend mode.
    /// </param>
    /// <param name="bounds">Computes the device-space bounds of everything <paramref name="paint"/> can touch; only called when a layer is needed.</param>
    /// <param name="paint">Draws the object, in full opacity, onto <see cref="_surface"/>.</param>
    /// <remarks>
    ///     The fast path (Normal blend mode, no soft mask, and either full opacity or a solid color)
    ///     paints straight
    ///     onto the target. Otherwise the object is painted onto a transparent scratch layer - with
    ///     the clip applied as usual - whose alpha is multiplied by the soft mask (when one is
    ///     active, <see cref="ApplyGsSoftMask"/>), and which is then composited onto the target with
    ///     the blend function and the opacity (<see cref="CompositeLayer"/>).
    /// </remarks>
    private void PaintBlended(float alpha, bool solidColor, Func<Rect> bounds, Action paint)
    {
        var needsLayer = _gs.SoftMask is not null || _gs.BlendMode != PdfBlendMode.Normal || (alpha < 1f && !solidColor);
        if (!needsLayer)
        {
            paint();
            return;
        }

        var region = ComputeLayerRegion(bounds());
        if (region.IsEmpty || alpha <= 0f)
        {
            return;
        }

        var mask = ActiveSoftMask();
        var target = _surface;
        var layer = RentLayer(target.Width, target.Height, region);
        var painted = false;
        try
        {
            _surface = layer;
            paint();
            painted = true;
        }
        finally
        {
            _surface = target;
            if (!painted)
            {
                // The layer may hold partial output: never reuse it.
                layer.Dispose();
            }
        }

        if (mask is not null)
        {
            ApplyGsSoftMask(mask, layer, region);
        }

        CompositeLayer(layer, target, region, alpha, _gs.BlendMode);
        ReturnLayer(layer);
    }

    /// <summary>
    ///     Converts an object's device-space bounds into the pixel region of the target that can be
    ///     affected: padded by <see cref="LayerRegionMargin"/>, and limited to the surface and to the
    ///     current clip's bounds. Non-finite bounds select the whole surface.
    /// </summary>
    /// <param name="bounds">The object's device-space bounds.</param>
    /// <returns>The region; empty when the object lies wholly outside the surface or the clip.</returns>
    private LayerRegion ComputeLayerRegion(Rect bounds)
    {
        if (bounds.IsEmpty)
        {
            return default;
        }

        var width = _surface.Width;
        var height = _surface.Height;
        var left = 0;
        var top = 0;
        var right = width;
        var bottom = height;
        if (float.IsFinite(bounds.Left) && float.IsFinite(bounds.Top) && float.IsFinite(bounds.Right) && float.IsFinite(bounds.Bottom))
        {
            left = ClampPixel(Math.Floor(bounds.Left) - LayerRegionMargin, width);
            top = ClampPixel(Math.Floor(bounds.Top) - LayerRegionMargin, height);
            right = ClampPixel(Math.Ceiling(bounds.Right) + LayerRegionMargin, width);
            bottom = ClampPixel(Math.Ceiling(bounds.Bottom) + LayerRegionMargin, height);
        }

        if (_gs.Clip is { } clip)
        {
            var clipBounds = clip.Bounds;
            if (clipBounds.IsEmpty)
            {
                return default;
            }

            left = Math.Max(left, ClampPixel(Math.Floor(clipBounds.Left) - 1, width));
            top = Math.Max(top, ClampPixel(Math.Floor(clipBounds.Top) - 1, height));
            right = Math.Min(right, ClampPixel(Math.Ceiling(clipBounds.Right) + 1, width));
            bottom = Math.Min(bottom, ClampPixel(Math.Ceiling(clipBounds.Bottom) + 1, height));
        }

        return new LayerRegion(left, top, right, bottom);
    }

    /// <summary>Clamps a pixel coordinate to <c>0</c>..<paramref name="limit"/>.</summary>
    private static int ClampPixel(double value, int limit) => (int)Math.Clamp(value, 0, limit);

    /// <summary>
    ///     Gets a layer that is fully transparent over <paramref name="region"/>: an idle pooled one
    ///     when available, otherwise a new surface (the same size as the render target, so it adds no
    ///     more than the pixels the target itself already holds, once per distinct target size in use).
    /// </summary>
    /// <param name="width">The layer width, in pixels.</param>
    /// <param name="height">The layer height, in pixels.</param>
    /// <param name="region">The region the renter will paint into, composite and read.</param>
    /// <remarks>
    ///     A pooled layer is cleared over exactly the region its next renter will use, at rent time,
    ///     rather than over the region its previous renter used at return time. Pool correctness then
    ///     does not depend on how the previous use's region compares with this one (a small object
    ///     followed by a larger one) nor on its painting having stayed inside that region; the cost is
    ///     the same single clear per use. A newly allocated surface is already transparent.
    /// </remarks>
    private Surface RentLayer(int width, int height, LayerRegion region)
    {
        for (var i = 0; i < _layerPool.Count; i++)
        {
            var candidate = _layerPool[i];
            if (candidate.Width == width && candidate.Height == height)
            {
                _layerPool.RemoveAt(i);
                for (var y = region.Top; y < region.Bottom; y++)
                {
                    candidate.GetRowSpan(y)[region.Left..region.Right].Clear();
                }

                return candidate;
            }
        }

        return new Surface(width, height);
    }

    /// <summary>
    ///     Keeps <paramref name="layer"/> for reuse (or disposes it when the pool is full); it is
    ///     cleared by the next <see cref="RentLayer"/> over the region that renter needs.
    /// </summary>
    /// <param name="layer">The layer that is no longer needed.</param>
    private void ReturnLayer(Surface layer)
    {
        if (_layerPool.Count >= MaxPooledLayers)
        {
            layer.Dispose();
            return;
        }

        _layerPool.Add(layer);
    }

    /// <summary>Disposes every pooled layer; called when a render ends, however it ends.</summary>
    private void DisposeLayerPool()
    {
        foreach (var layer in _layerPool)
        {
            layer.Dispose();
        }

        _layerPool.Clear();
    }

    /// <summary>
    ///     Draws a decoded image XObject through the current transformation matrix under the current
    ///     constant fill opacity and blend mode.
    /// </summary>
    /// <param name="image">
    ///     The decoded image, owned by the caller for this call only: for the Normal blend mode its
    ///     alpha channel is scaled in place by the opacity, which is exact for source-over.
    /// </param>
    private void PaintImageWithState(Surface image)
    {
        var ctm = _gs.CurrentTransform;
        if (_gs.BlendMode == PdfBlendMode.Normal && _gs.SoftMask is null)
        {
            ScaleSurfaceAlpha(image, _gs.FillAlpha);
            CompositeImageOntoSurface(image, ctm);
            return;
        }

        PaintBlended(_gs.FillAlpha, solidColor: false, () => UnitSquareBounds(ctm), () => CompositeImageOntoSurface(image, ctm));
    }

    /// <summary>Multiplies every pixel's alpha in <paramref name="surface"/> by <paramref name="alpha"/>; a no-op at full opacity.</summary>
    private static void ScaleSurfaceAlpha(Surface surface, float alpha)
    {
        if (alpha >= 1f)
        {
            return;
        }

        for (var y = 0; y < surface.Height; y++)
        {
            foreach (ref var pixel in surface.GetRowSpan(y))
            {
                pixel = ScaleColorAlpha(pixel, alpha);
            }
        }
    }

    /// <summary>The device-space bounding box of the unit square (an image's footprint) under <paramref name="ctm"/>.</summary>
    private static Rect UnitSquareBounds(Matrix3x2 ctm)
    {
        var a = Vector2.Transform(new Vector2(0, 0), ctm);
        var b = Vector2.Transform(new Vector2(1, 0), ctm);
        var c = Vector2.Transform(new Vector2(0, 1), ctm);
        var d = Vector2.Transform(new Vector2(1, 1), ctm);
        var minX = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        var maxX = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        var minY = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var maxY = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>
    ///     Composites <paramref name="region"/> of <paramref name="layer"/> onto
    ///     <paramref name="target"/> with a blend mode and a constant opacity.
    /// </summary>
    /// <param name="layer">The layer holding one painted object (straight alpha).</param>
    /// <param name="target">The surface to composite onto.</param>
    /// <param name="region">The region of both surfaces to composite.</param>
    /// <param name="alpha">The constant opacity multiplied into the layer's own alpha.</param>
    /// <param name="mode">The blend mode.</param>
    private static void CompositeLayer(Surface layer, Surface target, LayerRegion region, float alpha, PdfBlendMode mode)
    {
        for (var y = region.Top; y < region.Bottom; y++)
        {
            var source = layer.GetRowSpan(y);
            var destination = target.GetRowSpan(y);
            for (var x = region.Left; x < region.Right; x++)
            {
                if (source[x].A != 0)
                {
                    destination[x] = BlendPixel(destination[x], source[x], alpha, mode);
                }
            }
        }
    }

    /// <summary>
    ///     Blends one source pixel onto one backdrop pixel per ISO 32000-1 &#xA7;11.3.5: the source
    ///     color is first mixed with the blend function result in proportion to the backdrop alpha
    ///     (<c>Cs' = (1 - &#x3B1;b)&#xB7;Cs + &#x3B1;b&#xB7;B(Cb, Cs)</c>), then composited source-over with
    ///     the source alpha (its own alpha times the constant opacity).
    /// </summary>
    /// <param name="backdrop">The destination pixel (straight alpha).</param>
    /// <param name="source">The layer pixel (straight alpha).</param>
    /// <param name="alpha">The constant opacity.</param>
    /// <param name="mode">The blend mode.</param>
    /// <returns>The resulting destination pixel.</returns>
    private static Rgba32 BlendPixel(Rgba32 backdrop, Rgba32 source, float alpha, PdfBlendMode mode)
    {
        var sourceAlpha = source.A / 255f * alpha;
        var backdropAlpha = backdrop.A / 255f;
        var resultAlpha = backdropAlpha + sourceAlpha - (backdropAlpha * sourceAlpha);
        if (resultAlpha <= 0f)
        {
            return default;
        }

        var cb = new Vector3(backdrop.R, backdrop.G, backdrop.B) / 255f;
        var cs = new Vector3(source.R, source.G, source.B) / 255f;
        var mixed = mode == PdfBlendMode.Normal
            ? cs
            : (Vector3.One - new Vector3(backdropAlpha)) * cs + (new Vector3(backdropAlpha) * BlendColors(mode, cb, cs));
        var weight = sourceAlpha / resultAlpha;
        var result = ((1f - weight) * cb) + (weight * mixed);
        return new Rgba32(ToByte(result.X), ToByte(result.Y), ToByte(result.Z), ToByte(resultAlpha));
    }

    /// <summary>Converts a unit-range value to a byte, rounding away from zero like the core compositor.</summary>
    private static byte ToByte(float value) =>
        (byte)Math.Round(Math.Clamp(value, 0f, 1f) * 255f, MidpointRounding.AwayFromZero);

    /// <summary>The blend function <c>B(Cb, Cs)</c> for a non-Normal mode, on RGB colors in <c>0</c>..<c>1</c>.</summary>
    /// <param name="mode">The blend mode.</param>
    /// <param name="cb">The backdrop color.</param>
    /// <param name="cs">The source color.</param>
    private static Vector3 BlendColors(PdfBlendMode mode, Vector3 cb, Vector3 cs) => mode switch
    {
        PdfBlendMode.Hue => SetLuminosity(SetSaturation(cs, Saturation(cb)), Luminosity(cb)),
        PdfBlendMode.Saturation => SetLuminosity(SetSaturation(cb, Saturation(cs)), Luminosity(cb)),
        PdfBlendMode.Color => SetLuminosity(cs, Luminosity(cb)),
        PdfBlendMode.Luminosity => SetLuminosity(cb, Luminosity(cs)),
        _ => new Vector3(
            BlendChannel(mode, cb.X, cs.X),
            BlendChannel(mode, cb.Y, cs.Y),
            BlendChannel(mode, cb.Z, cs.Z)),
    };

    /// <summary>The separable blend function for one color channel (ISO 32000-1 &#xA7;11.3.5.2).</summary>
    /// <param name="mode">A separable blend mode.</param>
    /// <param name="cb">The backdrop channel value.</param>
    /// <param name="cs">The source channel value.</param>
    private static float BlendChannel(PdfBlendMode mode, float cb, float cs) => mode switch
    {
        PdfBlendMode.Multiply => cb * cs,
        PdfBlendMode.Screen => cb + cs - (cb * cs),
        PdfBlendMode.Overlay => HardLightChannel(cs, cb),
        PdfBlendMode.Darken => Math.Min(cb, cs),
        PdfBlendMode.Lighten => Math.Max(cb, cs),
        PdfBlendMode.ColorDodge => ColorDodgeChannel(cb, cs),
        PdfBlendMode.ColorBurn => ColorBurnChannel(cb, cs),
        PdfBlendMode.HardLight => HardLightChannel(cb, cs),
        PdfBlendMode.SoftLight => SoftLightChannel(cb, cs),
        PdfBlendMode.Difference => Math.Abs(cb - cs),
        PdfBlendMode.Exclusion => cb + cs - (2f * cb * cs),
        _ => cs,
    };

    /// <summary>Hard light: multiply for a dark source, screen for a light one.</summary>
    private static float HardLightChannel(float backdrop, float source) => source <= 0.5f
        ? backdrop * 2f * source
        : backdrop + ((2f * source) - 1f) - (backdrop * ((2f * source) - 1f));

    /// <summary>Color dodge: brightens the backdrop, saturating at <c>1</c>; a black backdrop stays black.</summary>
    private static float ColorDodgeChannel(float cb, float cs)
    {
        if (cb <= 0f)
        {
            return 0f;
        }

        return cs >= 1f ? 1f : Math.Min(1f, cb / (1f - cs));
    }

    /// <summary>Color burn: darkens the backdrop, saturating at <c>0</c>; a white backdrop stays white.</summary>
    private static float ColorBurnChannel(float cb, float cs)
    {
        if (cb >= 1f)
        {
            return 1f;
        }

        return cs <= 0f ? 0f : 1f - Math.Min(1f, (1f - cb) / cs);
    }

    /// <summary>Soft light: a gentler hard light that never reaches pure black or white from a mid source.</summary>
    private static float SoftLightChannel(float cb, float cs)
    {
        if (cs <= 0.5f)
        {
            return cb - ((1f - (2f * cs)) * cb * (1f - cb));
        }

        var d = cb <= 0.25f ? ((((16f * cb) - 12f) * cb) + 4f) * cb : MathF.Sqrt(cb);
        return cb + (((2f * cs) - 1f) * (d - cb));
    }

    /// <summary>The luminosity of a color (ISO 32000-1 &#xA7;11.3.5.3 <c>Lum</c>).</summary>
    private static float Luminosity(Vector3 color) => (0.3f * color.X) + (0.59f * color.Y) + (0.11f * color.Z);

    /// <summary>The saturation of a color: the spread between its largest and smallest channel.</summary>
    private static float Saturation(Vector3 color) =>
        Math.Max(color.X, Math.Max(color.Y, color.Z)) - Math.Min(color.X, Math.Min(color.Y, color.Z));

    /// <summary>
    ///     Moves a color along the gray axis until it has luminosity <paramref name="luminosity"/>,
    ///     then pulls it back into the RGB cube (<c>SetLum</c> with <c>ClipColor</c>).
    /// </summary>
    private static Vector3 SetLuminosity(Vector3 color, float luminosity)
    {
        var shifted = color + new Vector3(luminosity - Luminosity(color));
        var l = Luminosity(shifted);
        var n = Math.Min(shifted.X, Math.Min(shifted.Y, shifted.Z));
        var x = Math.Max(shifted.X, Math.Max(shifted.Y, shifted.Z));
        if (n < 0f)
        {
            shifted = new Vector3(l) + ((shifted - new Vector3(l)) * (l / (l - n)));
        }

        if (x > 1f)
        {
            shifted = new Vector3(l) + ((shifted - new Vector3(l)) * ((1f - l) / (x - l)));
        }

        return shifted;
    }

    /// <summary>
    ///     Rescales a color so its largest channel minus its smallest equals
    ///     <paramref name="saturation"/> (the smallest becomes <c>0</c>); a gray color becomes black
    ///     (<c>SetSat</c>).
    /// </summary>
    private static Vector3 SetSaturation(Vector3 color, float saturation)
    {
        var min = Math.Min(color.X, Math.Min(color.Y, color.Z));
        var max = Math.Max(color.X, Math.Max(color.Y, color.Z));
        return max > min ? (color - new Vector3(min)) * (saturation / (max - min)) : Vector3.Zero;
    }
}
