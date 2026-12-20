using System.IO.Compression;
using System.Linq;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Pptx.Tests;

/// <summary>
///     Unit-level tests for the Phase 1f public, slide-level rendering API
///     (<c>PptxDocument.Render.cs</c>'s <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/>/
///     <see cref="PptxDocument.Render(int, float, PptxRenderOptions?)"/>). Every test opens a
///     full, navigable, in-memory <c>.pptx</c>-shaped package built by <see cref="BuildRenderPackage"/>
///     (mirroring <see cref="PptxSystemIntegrationTests"/>'s own <c>BuildTextPackage</c>/
///     <c>BuildGeometryPaintPackage</c> pattern) and drives rendering purely through the public
///     <see cref="PptxDocument"/> surface, since this phase is pure integration of already-unit-
///     tested Phase 1c/1d/1e resolvers/painters.
/// </summary>
public partial class PptxRenderTests
{
    /// <summary>
    ///     Builds a full, navigable presentation package (presentation -&gt; slide -&gt; layout -&gt;
    ///     master -&gt; theme, each with its own relationships part) whose one slide's
    ///     <c>&lt;p:spTree&gt;</c> content is supplied verbatim by <paramref name="spTreeInnerXml"/>,
    ///     mirroring <see cref="PptxSystemIntegrationTests"/>'s own <c>BuildGeometryPaintPackage</c>/
    ///     <c>BuildTextPackage</c> helpers, extended with an optional embedded media part (for
    ///     picture-rendering tests).
    /// </summary>
    /// <param name="spTreeInnerXml">The slide's own <c>&lt;p:spTree&gt;</c> inner content.</param>
    /// <param name="masterTxStylesXml">The slide master's own <c>&lt;p:txStyles&gt;</c> inner content.</param>
    /// <param name="layoutPlaceholderXml">The slide layout's own <c>&lt;p:spTree&gt;</c> inner content.</param>
    /// <param name="media">
    ///     An optional embedded media part (extension, content type, bytes) referenced by the
    ///     slide's own relationship <c>rId2</c> - present only when a test's shape tree declares a
    ///     <c>&lt;p:pic&gt;</c> referencing <c>r:embed="rId2"</c>.
    /// </param>
    /// <param name="slideBackgroundXml">
    ///     The slide's own <c>&lt;p:cSld&gt;/&lt;p:bg&gt;</c> inner content (a <c>&lt;p:bgPr&gt;</c>
    ///     or <c>&lt;p:bgRef&gt;</c> element), or empty (the default) to omit <c>&lt;p:bg&gt;</c>
    ///     from the slide entirely.
    /// </param>
    /// <param name="layoutBackgroundXml">The slide's layout's own <c>&lt;p:bg&gt;</c> inner content - see <paramref name="slideBackgroundXml"/>.</param>
    /// <param name="masterBackgroundXml">That layout's master's own <c>&lt;p:bg&gt;</c> inner content - see <paramref name="slideBackgroundXml"/>.</param>
    /// <param name="themeBgFillStyleListXml">
    ///     The theme's own <c>&lt;a:fmtScheme&gt;/&lt;a:bgFillStyleLst&gt;</c> inner content (one or
    ///     more raw fill-definition elements, e.g. <c>&lt;a:solidFill&gt;...&lt;/a:solidFill&gt;</c>),
    ///     or empty (the default) to omit <c>&lt;a:fmtScheme&gt;</c> from the theme entirely - only
    ///     needed by a <c>&lt;p:bgRef&gt;</c>-based test.
    /// </param>
    /// <param name="masterShapeTreeXml">
    ///     The slide master's own <c>&lt;p:spTree&gt;</c> inner content, or empty (the default) for
    ///     an empty master shape tree - used (Phase 2 Follow-Up) by master decorative-shape tests.
    /// </param>
    /// <param name="masterMedia">
    ///     An optional embedded media part (extension, content type, bytes) owned by the slide
    ///     <em>master</em> (its own <c>ppt/slideMasters/_rels/slideMaster1.xml.rels</c>, referenced
    ///     via <c>r:embed="rId2"</c>) - present only when <paramref name="masterShapeTreeXml"/>
    ///     declares a <c>&lt;p:pic&gt;</c> referencing <c>r:embed="rId2"</c>, proving a
    ///     master-owned picture's relationship resolves against the master's own <c>.rels</c> file
    ///     rather than the slide's (see the companion planning report's <c>ownerPartPath</c>
    ///     bug-fix rationale).
    /// </param>
    /// <param name="layoutMedia">
    ///     An optional embedded media part (extension, content type, bytes) owned by the slide
    ///     <em>layout</em> (its own <c>ppt/slideLayouts/_rels/slideLayout1.xml.rels</c>, referenced
    ///     via <c>r:embed="rId2"</c>) - present only when <paramref name="layoutPlaceholderXml"/>
    ///     declares a <c>&lt;p:pic&gt;</c> referencing <c>r:embed="rId2"</c>. See
    ///     <paramref name="masterMedia"/>'s own remarks.
    /// </param>
    /// <param name="slideClrMapOvrXml">
    ///     The slide's own raw <c>&lt;p:clrMapOvr&gt;</c> inner content (an <c>&lt;a:overrideClrMapping
    ///     .../&gt;</c> or <c>&lt;a:masterClrMapping/&gt;</c> element), or empty (the default) to
    ///     omit <c>&lt;p:clrMapOvr&gt;</c> from the slide entirely - used by the
    ///     <c>&lt;p:clrMap&gt;</c>/<c>&lt;p:clrMapOvr&gt;</c> color-map fix's own render-level
    ///     regression test.
    /// </param>
    /// <param name="themeFillStyleListXml">
    ///     The theme's own <c>&lt;a:fmtScheme&gt;/&lt;a:fillStyleLst&gt;</c> inner content, or
    ///     empty (the default) to omit it - used by a <c>&lt;p:style&gt;/&lt;a:fillRef&gt;</c>-based
    ///     test (Phase 2 Follow-Up shape style references).
    /// </param>
    /// <param name="themeLnStyleListXml">
    ///     The theme's own <c>&lt;a:fmtScheme&gt;/&lt;a:lnStyleLst&gt;</c> inner content, or empty
    ///     (the default) to omit it - used by a <c>&lt;p:style&gt;/&lt;a:lnRef&gt;</c>-based test.
    /// </param>
    /// <param name="slideWidthEmu">
    ///     The presentation's own <c>&lt;p:sldSz cx="..."/&gt;</c> width, in EMU, or
    ///     <c>9144000</c> (the default - a standard 10" 4:3 slide width) - used by the default-
    ///     line-width render regression test to shrink the slide so a sub-pixel-at-the-default-
    ///     scale 9525 EMU stroke still renders as several solid pixels wide.
    /// </param>
    /// <param name="slideHeightEmu">
    ///     The presentation's own <c>&lt;p:sldSz cy="..."/&gt;</c> height, in EMU, or
    ///     <c>6858000</c> (the default - a standard 7.5" 4:3 slide height) - see
    ///     <paramref name="slideWidthEmu"/>'s own remarks.
    /// </param>
    /// <param name="additionalSlideSpTreeInnerXmls">
    ///     Optional additional slides' own <c>&lt;p:spTree&gt;</c> inner content, one per entry,
    ///     appended after the first slide (<paramref name="spTreeInnerXml"/>) - each additional
    ///     slide (<c>ppt/slides/slide2.xml</c>, <c>slide3.xml</c>, ...) references the same
    ///     <c>slideLayout1.xml</c>/master/theme as the first slide and declares no background/
    ///     color-map override of its own. <see langword="null"/> (the default) preserves this
    ///     helper's original single-slide package shape unchanged - used by the slide-number-field
    ///     render tests (<see cref="Render_SlideNumberFieldOnSecondSlideOfTwo_SubstitutesDifferentSlideNumber"/>)
    ///     to prove per-slide substitution against a genuine multi-slide deck, not a single slide
    ///     rendered twice.
    /// </param>
    /// <param name="slideSvgMedia">
    ///     An optional second embedded media part owned by the slide (extension, content type,
    ///     bytes) referenced via <c>r:embed="rId3"</c> - the SVG an <c>asvg:svgBlip</c> extension
    ///     references next to the PNG fallback in <paramref name="media"/>.
    /// </param>
    /// <param name="writeSlideSvgMediaPart">
    ///     When <see langword="false"/>, <paramref name="slideSvgMedia"/>'s relationship is
    ///     declared but its part is not written (a dangling relationship target).
    /// </param>
    /// <param name="extraSlideParts">
    ///     Optional additional XML parts the slide relates to (relationship ID, relationship type, part path
    ///     starting with <c>ppt/</c>, XML content) - for example a SmartArt diagram's data and drawing parts. An
    ///     empty relationship ID writes the part without a relationship (for example a part's own <c>.rels</c>).
    /// </param>
    private static MemoryStream BuildRenderPackage(
        string spTreeInnerXml,
        string masterTxStylesXml = "",
        string layoutPlaceholderXml = "",
        (string Extension, string ContentType, byte[] Bytes)? media = null,
        string slideBackgroundXml = "",
        string layoutBackgroundXml = "",
        string masterBackgroundXml = "",
        string themeBgFillStyleListXml = "",
        string masterShapeTreeXml = "",
        (string Extension, string ContentType, byte[] Bytes)? masterMedia = null,
        (string Extension, string ContentType, byte[] Bytes)? layoutMedia = null,
        string slideClrMapOvrXml = "",
        string themeFillStyleListXml = "",
        string themeLnStyleListXml = "",
        float slideWidthEmu = 9144000f,
        float slideHeightEmu = 6858000f,
        IReadOnlyList<string>? additionalSlideSpTreeInnerXmls = null,
        (string Extension, string ContentType, byte[] Bytes)? slideSvgMedia = null,
        bool writeSlideSvgMediaPart = true,
        IReadOnlyList<(string Id, string Type, string Path, string Xml)>? extraSlideParts = null)
    {
        // Distinct <Default Extension=".../> content-type entries, one per distinct extension
        // across all possible media owners (slide/layout/master), avoiding a duplicate
        // Default entry when two owners happen to share the same extension/content-type.
        var allMedia = new[] { media, layoutMedia, masterMedia, slideSvgMedia };
        var distinctMediaDefaults = allMedia
            .Where(m => m is not null)
            .Select(m => m!.Value)
            .GroupBy(m => m.Extension)
            .Select(g => g.First());

        var contentTypesXml =
            $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml" />
              <Default Extension="xml" ContentType="application/xml" />
              {string.Join("\n  ", distinctMediaDefaults.Select(m => $"""<Default Extension="{m.Extension}" ContentType="{m.ContentType}" />"""))}
            </Types>
            """;

        const string packageRelsXml =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="ppt/presentation.xml" />
            </Relationships>
            """;

        var presentationXml =
            $"""
            <p:presentation xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <p:sldSz cx="{slideWidthEmu:F0}" cy="{slideHeightEmu:F0}"/>
              <p:sldIdLst>
                <p:sldId id="256" r:id="rId2"/>
                {string.Join("\n    ", Enumerable.Range(0, additionalSlideSpTreeInnerXmls?.Count ?? 0).Select(i => $"""<p:sldId id="{257 + i}" r:id="rId{3 + i}"/>"""))}
              </p:sldIdLst>
            </p:presentation>
            """;

        var presentationRelsXml =
            $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide1.xml" />
              {string.Join("\n  ", Enumerable.Range(0, additionalSlideSpTreeInnerXmls?.Count ?? 0).Select(i => $"""<Relationship Id="rId{3 + i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide{2 + i}.xml" />"""))}
            </Relationships>
            """;

        var slideXml =
            $"""
            <p:sld xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <p:cSld>
                {(slideBackgroundXml.Length > 0 ? $"""<p:bg>{slideBackgroundXml}</p:bg>""" : string.Empty)}
                <p:spTree>
                  {spTreeInnerXml}
                </p:spTree>
              </p:cSld>
              {(slideClrMapOvrXml.Length > 0 ? $"""<p:clrMapOvr>{slideClrMapOvrXml}</p:clrMapOvr>""" : string.Empty)}
            </p:sld>
            """;

        var slideRelsXml =
            $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout" Target="../slideLayouts/slideLayout1.xml" />
              {(media is { } m2 ? $"""<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="../media/image1.{m2.Extension}" />""" : string.Empty)}
              {(slideSvgMedia is { } sm ? $"""<Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="../media/image2.{sm.Extension}" />""" : string.Empty)}
              {string.Join("\n  ", (extraSlideParts ?? []).Where(p => p.Id.Length > 0).Select(p => $"""<Relationship Id="{p.Id}" Type="{p.Type}" Target="../{p.Path["ppt/".Length..]}" />"""))}
            </Relationships>
            """;

        var layoutXml =
            $"""
            <p:sldLayout xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <p:cSld>
                {(layoutBackgroundXml.Length > 0 ? $"""<p:bg>{layoutBackgroundXml}</p:bg>""" : string.Empty)}
                <p:spTree>{layoutPlaceholderXml}</p:spTree>
              </p:cSld>
            </p:sldLayout>
            """;

        var layoutRelsXml =
            $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster" Target="../slideMasters/slideMaster1.xml" />
              {(layoutMedia is { } lm ? $"""<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="../media/layoutImage1.{lm.Extension}" />""" : string.Empty)}
            </Relationships>
            """;

        var masterXml =
            $"""
            <p:sldMaster xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <p:cSld>
                {(masterBackgroundXml.Length > 0 ? $"""<p:bg>{masterBackgroundXml}</p:bg>""" : string.Empty)}
                <p:spTree>{masterShapeTreeXml}</p:spTree>
              </p:cSld>
              <p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2"/>
              <p:txStyles>{masterTxStylesXml}</p:txStyles>
            </p:sldMaster>
            """;

        var masterRelsXml =
            $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme" Target="../theme/theme1.xml" />
              {(masterMedia is { } mm ? $"""<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="../media/masterImage1.{mm.Extension}" />""" : string.Empty)}
            </Relationships>
            """;

        var fillStyleLstXml = themeFillStyleListXml.Length > 0 ? $"<a:fillStyleLst>{themeFillStyleListXml}</a:fillStyleLst>" : string.Empty;
        var lnStyleLstXml = themeLnStyleListXml.Length > 0 ? $"<a:lnStyleLst>{themeLnStyleListXml}</a:lnStyleLst>" : string.Empty;
        var bgFillStyleLstXml = themeBgFillStyleListXml.Length > 0 ? $"<a:bgFillStyleLst>{themeBgFillStyleListXml}</a:bgFillStyleLst>" : string.Empty;
        var fmtSchemeXml = themeBgFillStyleListXml.Length > 0 || themeFillStyleListXml.Length > 0 || themeLnStyleListXml.Length > 0
            ? $"""
              <a:fmtScheme name="TestFormat">
                {fillStyleLstXml}
                {lnStyleLstXml}
                {bgFillStyleLstXml}
              </a:fmtScheme>
              """
            : string.Empty;

        var themeXml =
            $$"""
            <a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="TestTheme">
              <a:themeElements>
                <a:clrScheme name="Test">
                  <a:dk1><a:srgbClr val="101010"/></a:dk1>
                  <a:lt1><a:srgbClr val="F0F0F0"/></a:lt1>
                  <a:dk2><a:srgbClr val="202020"/></a:dk2>
                  <a:lt2><a:srgbClr val="E0E0E0"/></a:lt2>
                  <a:accent1><a:srgbClr val="4472C4"/></a:accent1>
                  <a:accent2><a:srgbClr val="ED7D31"/></a:accent2>
                  <a:accent3><a:srgbClr val="A5A5A5"/></a:accent3>
                  <a:accent4><a:srgbClr val="FFC000"/></a:accent4>
                  <a:accent5><a:srgbClr val="5B9BD5"/></a:accent5>
                  <a:accent6><a:srgbClr val="70AD47"/></a:accent6>
                  <a:hlink><a:srgbClr val="0563C1"/></a:hlink>
                  <a:folHlink><a:srgbClr val="954F72"/></a:folHlink>
                </a:clrScheme>
                <a:fontScheme name="TestFonts">
                  <a:majorFont><a:latin typeface="Calibri Light"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont>
                  <a:minorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont>
                </a:fontScheme>
                {{fmtSchemeXml}}
              </a:themeElements>
            </a:theme>
            """;

        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteTextEntry(archive, "[Content_Types].xml", contentTypesXml);
            WriteTextEntry(archive, "_rels/.rels", packageRelsXml);
            WriteTextEntry(archive, "ppt/presentation.xml", presentationXml);
            WriteTextEntry(archive, "ppt/_rels/presentation.xml.rels", presentationRelsXml);
            WriteTextEntry(archive, "ppt/slides/slide1.xml", slideXml);
            WriteTextEntry(archive, "ppt/slides/_rels/slide1.xml.rels", slideRelsXml);
            foreach (var extraPart in extraSlideParts ?? [])
            {
                WriteTextEntry(archive, extraPart.Path, extraPart.Xml);
            }

            // Additional slides (slide2.xml, slide3.xml, ...), when present, share the same
            // layout/master/theme as slide 1 and declare no background/color-map override of
            // their own - see additionalSlideSpTreeInnerXmls's own remarks.
            if (additionalSlideSpTreeInnerXmls is not null)
            {
                for (var i = 0; i < additionalSlideSpTreeInnerXmls.Count; i++)
                {
                    var additionalSlideNumber = i + 2;
                    var additionalSlideXml =
                        $"""
                        <p:sld xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                          <p:cSld>
                            <p:spTree>
                              {additionalSlideSpTreeInnerXmls[i]}
                            </p:spTree>
                          </p:cSld>
                        </p:sld>
                        """;
                    const string additionalSlideRelsXml =
                        """
                        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout" Target="../slideLayouts/slideLayout1.xml" />
                        </Relationships>
                        """;
                    WriteTextEntry(archive, $"ppt/slides/slide{additionalSlideNumber}.xml", additionalSlideXml);
                    WriteTextEntry(archive, $"ppt/slides/_rels/slide{additionalSlideNumber}.xml.rels", additionalSlideRelsXml);
                }
            }

            WriteTextEntry(archive, "ppt/slideLayouts/slideLayout1.xml", layoutXml);
            WriteTextEntry(archive, "ppt/slideLayouts/_rels/slideLayout1.xml.rels", layoutRelsXml);
            WriteTextEntry(archive, "ppt/slideMasters/slideMaster1.xml", masterXml);
            WriteTextEntry(archive, "ppt/slideMasters/_rels/slideMaster1.xml.rels", masterRelsXml);
            WriteTextEntry(archive, "ppt/theme/theme1.xml", themeXml);

            if (media is { } writtenMedia)
            {
                WriteBinaryEntry(archive, $"ppt/media/image1.{writtenMedia.Extension}", writtenMedia.Bytes);
            }

            if (slideSvgMedia is { } writtenSvgMedia && writeSlideSvgMediaPart)
            {
                WriteBinaryEntry(archive, $"ppt/media/image2.{writtenSvgMedia.Extension}", writtenSvgMedia.Bytes);
            }

            if (layoutMedia is { } writtenLayoutMedia)
            {
                WriteBinaryEntry(archive, $"ppt/media/layoutImage1.{writtenLayoutMedia.Extension}", writtenLayoutMedia.Bytes);
            }

            if (masterMedia is { } writtenMasterMedia)
            {
                WriteBinaryEntry(archive, $"ppt/media/masterImage1.{writtenMasterMedia.Extension}", writtenMasterMedia.Bytes);
            }
        }

        stream.Position = 0;
        return stream;
    }

    private static void WriteTextEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var entryStream = entry.Open();
        using var writer = new StreamWriter(entryStream, Encoding.UTF8);
        writer.Write(content);
    }

    private static void WriteBinaryEntry(ZipArchive archive, string name, byte[] content)
    {
        var entry = archive.CreateEntry(name);
        using var entryStream = entry.Open();
        entryStream.Write(content, 0, content.Length);
    }

    /// <summary>Builds a minimal, valid single-pixel PNG's encoded bytes, via the core <see cref="PngCodec"/>.</summary>
    private static byte[] BuildPngBytes(Rgba32 color)
    {
        using var surface = new Surface(1, 1);
        surface[0, 0] = color;
        using var buffer = new MemoryStream();
        PngCodec.Save(surface, buffer);
        return buffer.ToArray();
    }

    /// <summary>A single, full-slide-sized freeform shape with a solid red fill.</summary>
    private const string RedFullSlideShapeXml =
        """
        <p:sp>
          <p:nvSpPr>
            <p:cNvPr id="2" name="Rect"/>
            <p:cNvSpPr/>
            <p:nvPr/>
          </p:nvSpPr>
          <p:spPr>
            <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
            <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
            <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
          </p:spPr>
        </p:sp>
        """;

    // --- Basic shape rendering -----------------------------------------------------------------

    /// <summary>Proves a single, full-slide solid-filled shape paints its fill color across the rendered surface.</summary>
    [Fact]
    public void Render_SingleFullSlideShape_PaintsFillColorAcrossSurface()
    {
        using var stream = BuildRenderPackage(RedFullSlideShapeXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[1, 1]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[98, 98]);
    }

    /// <summary>Proves the surface is cleared to the default opaque-white background before any shape paints, for pixels outside every shape's own footprint.</summary>
    [Fact]
    public void Render_DefaultOptions_ClearsUnpaintedAreaToOpaqueWhite()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="2" name="Small"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="1000000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="0000FF"/></a:solidFill>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        // The small blue shape occupies only the top-left ~11x15 pixel corner (1,000,000 / 9,144,000
        // * 100 ~= 10.9; 1,000,000 / 6,858,000 * 100 ~= 14.6) - the bottom-right corner is untouched.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[90, 90]);
    }

    /// <summary>Proves a caller-supplied <see cref="PptxRenderOptions.BackgroundColor"/> clears the surface to that color instead of the default opaque white.</summary>
    [Fact]
    public void Render_CustomBackgroundColor_ClearsToThatColor()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);
        var options = new PptxRenderOptions { BackgroundColor = new Rgba32(10, 20, 30, 255) };

        using var surface = document.Render(0, 20, 20, options);

        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[5, 5]);
    }

    /// <summary>Proves a fully transparent custom background color is honored (reproducing a transparent render).</summary>
    [Fact]
    public void Render_FullyTransparentBackgroundColor_ClearsToTransparent()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);
        var options = new PptxRenderOptions { BackgroundColor = new Rgba32(0, 0, 0, 0) };

        using var surface = document.Render(0, 20, 20, options);

        Assert.Equal(new Rgba32(0, 0, 0, 0), surface[5, 5]);
    }

    /// <summary>Proves an empty shape tree renders a surface filled with only the background color (no painted shapes at all).</summary>
    [Fact]
    public void Render_EmptyShapeTree_RendersOnlyBackground()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        for (var y = 0; y < 50; y++)
        {
            for (var x = 0; x < 50; x++)
            {
                Assert.Equal(new Rgba32(255, 255, 255, 255), surface[x, y]);
            }
        }
    }

    // --- Slide/layout/master background fill (<p:bg>) -----------------------------------------

    /// <summary>A <c>&lt;p:bgPr&gt;</c> inner content declaring an opaque solid green fill.</summary>
    private const string GreenSolidBgPrXml =
        """<p:bgPr><a:solidFill><a:srgbClr val="00FF00"/></a:solidFill><a:effectLst/></p:bgPr>""";

    /// <summary>Proves a slide's own solid-fill <c>&lt;p:bg&gt;</c> paints across the full slide, beneath (and visible outside) its own shape tree.</summary>
    [Fact]
    public void Render_SlideLevelSolidBackground_PaintsAcrossFullSlide()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty, slideBackgroundXml: GreenSolidBgPrXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[0, 0]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 25]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[49, 49]);
    }

    /// <summary>Proves a slide's own background fill paints first, with its own shape tree content still painting on top of it.</summary>
    [Fact]
    public void Render_SlideLevelBackgroundWithShape_ShapePaintsOnTopOfBackground()
    {
        const string smallBlueShapeXml =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="2" name="Small"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="1000000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="0000FF"/></a:solidFill>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(smallBlueShapeXml, slideBackgroundXml: GreenSolidBgPrXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        // The small blue shape occupies only the top-left corner (see Render_DefaultOptions_
        // ClearsUnpaintedAreaToOpaqueWhite's own remarks for the EMU -> pixel math) - it must
        // paint on top of the green background there, while the green background remains visible
        // everywhere else.
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[1, 1]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[90, 90]);
    }

    /// <summary>Proves a layout's own <c>&lt;p:bg&gt;</c> paints when the slide itself declares none.</summary>
    [Fact]
    public void Render_LayoutLevelSolidBackground_PaintsWhenSlideDeclaresNone()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty, layoutBackgroundXml: GreenSolidBgPrXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 25]);
    }

    /// <summary>Proves a master's own <c>&lt;p:bg&gt;</c> paints when neither the slide nor its layout declares one.</summary>
    [Fact]
    public void Render_MasterLevelSolidBackground_PaintsWhenNeitherSlideNorLayoutDeclaresOne()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty, masterBackgroundXml: GreenSolidBgPrXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 25]);
    }

    /// <summary>Proves the slide's own <c>&lt;p:bg&gt;</c> takes priority over both its layout's and its master's own <c>&lt;p:bg&gt;</c>.</summary>
    [Fact]
    public void Render_SlideLevelBackground_TakesPriorityOverLayoutAndMasterBackgrounds()
    {
        const string blueSolidBgPrXml = """<p:bgPr><a:solidFill><a:srgbClr val="0000FF"/></a:solidFill><a:effectLst/></p:bgPr>""";
        const string redSolidBgPrXml = """<p:bgPr><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:effectLst/></p:bgPr>""";
        using var stream = BuildRenderPackage(
            spTreeInnerXml: string.Empty,
            slideBackgroundXml: GreenSolidBgPrXml,
            layoutBackgroundXml: blueSolidBgPrXml,
            masterBackgroundXml: redSolidBgPrXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 25]);
    }

    /// <summary>Proves a layout's own <c>&lt;p:bg&gt;</c> takes priority over its master's own <c>&lt;p:bg&gt;</c> when the slide itself declares none.</summary>
    [Fact]
    public void Render_LayoutLevelBackground_TakesPriorityOverMasterBackgroundWhenSlideDeclaresNone()
    {
        const string redSolidBgPrXml = """<p:bgPr><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:effectLst/></p:bgPr>""";
        using var stream = BuildRenderPackage(
            spTreeInnerXml: string.Empty,
            layoutBackgroundXml: GreenSolidBgPrXml,
            masterBackgroundXml: redSolidBgPrXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 25]);
    }

    /// <summary>Proves that when none of the slide/layout/master declare a <c>&lt;p:bg&gt;</c>, rendering falls back unchanged to <see cref="PptxRenderOptions.BackgroundColor"/>.</summary>
    [Fact]
    public void Render_NoBackgroundAnywhere_FallsBackToOptionsBackgroundColor()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);
        var options = new PptxRenderOptions { BackgroundColor = new Rgba32(10, 20, 30, 255) };

        using var surface = document.Render(0, 50, 50, options);

        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[25, 25]);
    }

    /// <summary>Proves a slide's own theme-indexed <c>&lt;p:bgRef&gt;</c> background resolves the matched <c>&lt;a:bgFillStyleLst&gt;</c> entry, substituting its own color child for the entry's <c>phClr</c> token.</summary>
    [Fact]
    public void Render_SlideLevelThemeIndexedBackgroundReference_ResolvesBgFillStyleListEntryWithPhClrSubstitution()
    {
        // idx 1001 is the bgFillStyleLst's first (0-based) entry; its own phClr token is
        // substituted with the <p:bgRef>'s own srgbClr child (FF00FF, magenta).
        const string bgRefXml = """<p:bgRef idx="1001"><a:srgbClr val="FF00FF"/></p:bgRef>""";
        const string bgFillStyleListXml = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>""";
        using var stream = BuildRenderPackage(
            spTreeInnerXml: string.Empty,
            slideBackgroundXml: bgRefXml,
            themeBgFillStyleListXml: bgFillStyleListXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(255, 0, 255, 255), surface[25, 25]);
    }

    /// <summary>Proves a <c>&lt;p:bgRef idx="0"&gt;</c> (the ECMA-376 "no background" sentinel) paints nothing, falling through to the default opaque-white clear.</summary>
    [Fact]
    public void Render_SlideLevelThemeIndexedBackgroundReferenceIdxZero_PaintsNoBackground()
    {
        const string bgRefXml = """<p:bgRef idx="0"><a:srgbClr val="FF00FF"/></p:bgRef>""";
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty, slideBackgroundXml: bgRefXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[25, 25]);
    }

    /// <summary>
    ///     Proves the EMU-to-pixel base transform does not suffer integer-division truncation to
    ///     zero (a shape occupying the slide's full EMU extent must still paint at a requested
    ///     pixel size far smaller than the EMU magnitude).
    /// </summary>
    [Fact]
    public void Render_SmallPixelDimensionsAgainstLargeEmuSlideSize_DoesNotTruncateTransformToZero()
    {
        using var stream = BuildRenderPackage(RedFullSlideShapeXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 4, 3);

        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[2, 1]);
    }

    /// <summary>Proves two overlapping shapes composite in document order - the later, overlapping shape paints on top of the earlier one.</summary>
    [Fact]
    public void Render_TwoOverlappingShapes_LaterShapePaintsOnTopInDocumentOrder()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="2" name="Back"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
              </p:spPr>
            </p:sp>
            <p:sp>
              <p:nvSpPr><p:cNvPr id="3" name="Front"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="00FF00"/></a:solidFill>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 25]);
    }

    /// <summary>Proves a shape with no resolvable <c>&lt;a:xfrm&gt;</c> anywhere is skipped silently (no exception, no painted pixels).</summary>
    [Fact]
    public void Render_ShapeWithNoXfrm_SkippedSilently()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="2" name="NoXfrm"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves a <c>&lt;p:cxnSp&gt;</c> straight connector (Phase 2 Follow-Up: Connector Shape
    ///     Rendering) actually paints a visible diagonal line - the real, positive replacement for
    ///     the old "connectors are silently skipped" behavior this phase removes.
    /// </summary>
    [Fact]
    public void Render_StraightConnector_PaintsDiagonalLineAtExpectedPixels()
    {
        const string spTreeInnerXml =
            """
            <p:cxnSp>
              <p:nvCxnSpPr><p:cNvPr id="2" name="Connector"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="straightConnector1"><a:avLst/></a:prstGeom>
                <a:ln w="914400"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln>
              </p:spPr>
            </p:cxnSp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        // The connector's own local geometry runs from (0,0) to (w,h) - its full diagonal, here
        // coincident with the slide's own full extent - so its midpoint lands at pixel (50,50).
        // A point well off that diagonal (the top-right corner) must stay unpainted.
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[95, 5]);
    }

    /// <summary>
    ///     Proves the zero-height (perfectly horizontal) connector bug fix: a connector whose own
    ///     <c>&lt;a:ext cy="0"/&gt;</c> (confirmed in the real-world
    ///     <c>pythonpptx-shp-connector-props.pptx</c> fixture's own second slide) still paints its
    ///     horizontal line rather than degrading to <see cref="Geometry.Path.Empty"/> under the
    ///     ordinary preset-geometry "non-positive bounding box" guard.
    /// </summary>
    [Fact]
    public void Render_ZeroHeightHorizontalConnector_PaintsLineWithoutDegradingToEmpty()
    {
        const string spTreeInnerXml =
            """
            <p:cxnSp>
              <p:nvCxnSpPr><p:cNvPr id="2" name="Connector"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr>
              <p:spPr>
                <a:xfrm><a:off x="1000000" y="3000000"/><a:ext cx="5000000" cy="0"/></a:xfrm>
                <a:prstGeom prst="straightConnector1"><a:avLst/></a:prstGeom>
                <a:ln w="457200"><a:solidFill><a:srgbClr val="0000FF"/></a:solidFill></a:ln>
              </p:spPr>
            </p:cxnSp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        // 1000000 EMU is roughly 10.9px (x), and 3000000 EMU is roughly 43.8px (y, out of the
        // slide's 6858000 EMU height), within a 9144000x6858000 slide rendered at 100x100 pixels.
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[33, 43]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[33, 10]);
    }

    /// <summary>
    ///     Proves a connector's own <c>&lt;a:tailEnd type="triangle"/&gt;</c> arrowhead actually
    ///     paints extra ink beyond the plain stroked line width - the triangle's tip sits at the
    ///     connector's own end point and its base flares out well past the line's own thickness.
    /// </summary>
    [Fact]
    public void Render_ConnectorWithTailArrowhead_PaintsArrowheadNearEndpoint()
    {
        const string spTreeInnerXml =
            """
            <p:cxnSp>
              <p:nvCxnSpPr><p:cNvPr id="2" name="Connector"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr>
              <p:spPr>
                <a:xfrm><a:off x="1000000" y="1000000"/><a:ext cx="0" cy="4000000"/></a:xfrm>
                <a:prstGeom prst="straightConnector1"><a:avLst/></a:prstGeom>
                <a:ln w="182880"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:tailEnd type="triangle" w="lg" len="lg"/></a:ln>
              </p:spPr>
            </p:cxnSp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 200, 200);

        // The connector is a vertical line (cx=0) from (1000000,1000000) to (1000000,5000000) EMU
        // - rendered at 200x200px against a 9144000x6858000 slide, that is roughly (21.9, 29.2)
        // to (21.9, 145.8) in pixel space, centered on x=22. A thin (182880 EMU, about 4px) line
        // alone would never paint more than ~2px either side of that centerline; the "lg" triangle
        // tailEnd arrowhead flares out much further than that just above its tip at the endpoint
        // - assert a pixel well off the centerline (x=15, 7px off-center), just above the endpoint
        // (within the arrowhead's own flared base, not the plain line), is red.
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[15, 122]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[15, 60]);
    }

    /// <summary>
    ///     Scans <paramref name="surface"/>'s own <c>[x0,x1) x [y0,y1)</c> rectangle for the
    ///     presence of both <paramref name="first"/> and <paramref name="second"/> pixel colors,
    ///     mirroring <c>PptxFixturesCorpusTests</c>'s own identically-named helper (kept as a
    ///     separate, private copy here since the two test classes do not share a common base type).
    /// </summary>
    private static void AssertRegionContainsBothColors(Surface surface, int x0, int y0, int x1, int y1, Rgba32 first, Rgba32 second)
    {
        var sawFirst = false;
        var sawSecond = false;
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                var pixel = surface[x, y];
                if (pixel == first)
                {
                    sawFirst = true;
                }
                else if (pixel == second)
                {
                    sawSecond = true;
                }
            }
        }

        Assert.True(sawFirst, $"Expected to find color {first} somewhere in region ({x0},{y0})-({x1},{y1}), but did not.");
        Assert.True(sawSecond, $"Expected to find color {second} somewhere in region ({x0},{y0})-({x1},{y1}), but did not.");
    }

    /// <summary>
    ///     Proves the fix for the line/stroke-fill transform-composition gap this quality-retry
    ///     exists to close: a shape positioned away from the render surface's own origin, with
    ///     <c>&lt;a:noFill/&gt;</c> shape fill and a thick <c>&lt;a:ln&gt;&lt;a:pattFill
    ///     prst="horz"&gt;...&lt;/a:pattFill&gt;&lt;/a:ln&gt;</c> stroke, must paint a genuine,
    ///     correctly-positioned alternating foreground/background stripe pattern along its stroke
    ///     band - not a single flat color.
    /// </summary>
    /// <remarks>
    ///     Rendered against a deliberately small 1"x1" slide (914400x914400 EMU) at 288x288px -
    ///     exactly <c>3175</c> EMU/pixel, chosen so the pattern tile's own fixed <c>8x8</c>-pixel,
    ///     <c>9525</c>-EMU-per-tile-pixel size (<see cref="PptxPatternTileRenderer.TileSize"/>)
    ///     maps to an exact <c>3</c> surface pixels per tile pixel (<c>9525 / 3175 = 3</c>), giving
    ///     a clean, exactly-reproducible <c>24</c>-surface-pixel vertical repeat period for the
    ///     <c>horz</c> preset's alternating rows. Before this fix, <c>RenderShape</c>'s
    ///     stroke-outline <c>FillPaint</c> call composed <see cref="System.Numerics.Matrix3x2.Identity"/>
    ///     instead of the shape's own local-to-surface transform into the pattern tile's own
    ///     <see cref="Drawing.TilePaint.Transform"/> - with no transform composed at all (missing
    ///     both the shape's own position <em>and</em> the slide's own EMU-to-pixel scale), the
    ///     pattern tile's addressed texel barely moves across this small render surface, so the
    ///     entire stroke band collapses onto a single tile pixel's color (here, the foreground
    ///     color, since tile pixel (0,0) is foreground for <c>horz</c>) - this test's "both colors
    ///     present" assertion would have failed against that pre-fix behavior (only the foreground
    ///     color would ever appear), and passes only once the real transform is composed.
    /// </remarks>
    [Fact]
    public void Render_ShapeWithPatternFillStroke_PaintsCorrectlyTransformedStripesNotFlatColor()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="2" name="PatternStrokeRect"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="152400" y="152400"/><a:ext cx="609600" cy="457200"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:noFill/>
                <a:ln w="228600">
                  <a:pattFill prst="horz">
                    <a:fgClr><a:srgbClr val="2CB731"/></a:fgClr>
                    <a:bgClr><a:srgbClr val="C0504D"/></a:bgClr>
                  </a:pattFill>
                </a:ln>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, slideWidthEmu: 914400f, slideHeightEmu: 914400f);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 288, 288);

        var fg = new Rgba32(0x2C, 0xB7, 0x31, 255);
        var bg = new Rgba32(0xC0, 0x50, 0x4D, 255);

        // The rectangle's own top edge sits at pixel row 48 (152400 / 3175); its 228600-EMU-wide
        // (72px) stroke is centered on that edge, spanning roughly rows [12,84]. Sampling that
        // whole band at a column well inside the shape's own left/right extent (x=144, the
        // rectangle's own horizontal center) proves both the resolved foreground and background
        // colors genuinely alternate across the band, rather than the band collapsing to a single
        // flat color (the pre-fix identity-transform bug).
        AssertRegionContainsBothColors(surface, 140, 12, 148, 84, fg, bg);
    }

    /// <summary>
    ///     Proves the identical fix for a <c>&lt;p:cxnSp&gt;</c> connector's own stroke: a
    ///     horizontal connector positioned away from the render surface's own origin, with a
    ///     thick <c>&lt;a:ln&gt;&lt;a:pattFill prst="horz"&gt;...&lt;/a:pattFill&gt;&lt;/a:ln&gt;</c>
    ///     stroke, must paint a genuine alternating stripe pattern across its own stroke band - not
    ///     a single flat color. Mirrors
    ///     <see cref="Render_ShapeWithPatternFillStroke_PaintsCorrectlyTransformedStripesNotFlatColor"/>'s
    ///     own rationale and EMU/pixel scale choice, applied to <c>RenderConnector</c>'s own
    ///     stroke-outline <c>FillPaint</c> call site instead of <c>RenderShape</c>'s.
    /// </summary>
    [Fact]
    public void Render_ConnectorWithPatternFillStroke_PaintsCorrectlyTransformedStripesNotFlatColor()
    {
        const string spTreeInnerXml =
            """
            <p:cxnSp>
              <p:nvCxnSpPr><p:cNvPr id="2" name="PatternStrokeConnector"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr>
              <p:spPr>
                <a:xfrm><a:off x="76200" y="304800"/><a:ext cx="609600" cy="0"/></a:xfrm>
                <a:prstGeom prst="straightConnector1"><a:avLst/></a:prstGeom>
                <a:ln w="228600">
                  <a:pattFill prst="horz">
                    <a:fgClr><a:srgbClr val="2CB731"/></a:fgClr>
                    <a:bgClr><a:srgbClr val="C0504D"/></a:bgClr>
                  </a:pattFill>
                </a:ln>
              </p:spPr>
            </p:cxnSp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, slideWidthEmu: 914400f, slideHeightEmu: 914400f);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 288, 288);

        var fg = new Rgba32(0x2C, 0xB7, 0x31, 255);
        var bg = new Rgba32(0xC0, 0x50, 0x4D, 255);

        // The connector's own horizontal line sits at pixel row 96 (304800 / 3175); its
        // 228600-EMU-wide (72px) stroke is centered on that line, spanning roughly rows [60,132].
        // Sampling that whole band at a column well inside the connector's own horizontal extent
        // (x=120, inside [24,216]) proves both colors genuinely alternate across the band.
        AssertRegionContainsBothColors(surface, 116, 60, 124, 132, fg, bg);
    }

    /// <summary>
    ///     Proves the slide-level background-fill transform-composition fix: a slide's own
    ///     <c>&lt;p:bg&gt;&lt;p:bgPr&gt;&lt;a:pattFill prst="horz"&gt;...&lt;/a:pattFill&gt;&lt;/p:bgPr&gt;&lt;/p:bg&gt;</c>
    ///     background must paint a genuine, correctly-scaled alternating foreground/background
    ///     stripe pattern across the slide - not a single flat color.
    /// </summary>
    /// <remarks>
    ///     Mirrors <see cref="Render_ShapeWithPatternFillStroke_PaintsCorrectlyTransformedStripesNotFlatColor"/>'s
    ///     own rationale and EMU/pixel scale choice (a 1"x1", <c>914400x914400</c> EMU slide
    ///     rendered at <c>288x288</c> px, giving exactly <c>3175</c> EMU/pixel and an exact
    ///     <c>3</c> surface pixels per <c>8x8</c>-pixel pattern tile pixel, i.e. a clean
    ///     <c>24</c>-surface-pixel vertical repeat period for the <c>horz</c> preset), applied to
    ///     the slide-level background-fill call site (<c>PptxDocument.Render.cs</c>'s own
    ///     <c>Render</c> method) instead of a shape/connector's own stroke. Before this fix, the
    ///     background fill's own <c>FillPaint</c> call composed <see cref="System.Numerics.Matrix3x2.Identity"/>
    ///     instead of the slide's own EMU-to-pixel <c>baseTransform</c> into the pattern tile's
    ///     own <see cref="Drawing.TilePaint.Transform"/>, so the entire slide collapsed onto a
    ///     single tile pixel's color - this test's "both colors present" assertion would have
    ///     failed against that pre-fix behavior (only the foreground color would ever appear), and
    ///     passes only once the real transform is composed.
    /// </remarks>
    [Fact]
    public void Render_SlideLevelPatternFillBackground_PaintsCorrectlyTransformedStripesNotFlatColor()
    {
        const string patternBgPrXml =
            """<p:bgPr><a:pattFill prst="horz"><a:fgClr><a:srgbClr val="2CB731"/></a:fgClr><a:bgClr><a:srgbClr val="C0504D"/></a:bgClr></a:pattFill><a:effectLst/></p:bgPr>""";
        using var stream = BuildRenderPackage(
            spTreeInnerXml: string.Empty, slideBackgroundXml: patternBgPrXml,
            slideWidthEmu: 914400f, slideHeightEmu: 914400f);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 288, 288);

        var fg = new Rgba32(0x2C, 0xB7, 0x31, 255);
        var bg = new Rgba32(0xC0, 0x50, 0x4D, 255);

        // Sample two full 24px repeat periods (rows [0,48)) across the full slide width to prove
        // both the resolved foreground and background colors genuinely alternate, rather than the
        // whole slide collapsing to a single flat color (the pre-fix identity-transform bug).
        AssertRegionContainsBothColors(surface, 0, 0, 288, 48, fg, bg);
    }

    /// <summary>
    ///     Proves a slide's own <c>&lt;p:bg&gt;&lt;p:bgPr&gt;&lt;a:blipFill&gt;</c> picture
    ///     background fill is resolved and painted across the full slide (not rejected as
    ///     unsupported) - <c>ResolveSlideBackgroundFill</c> threads each tier's own
    ///     <c>resolveBlipImage</c> callback into the shared <c>ResolveFill</c> pipeline
    ///     exactly like every other fill context.
    /// </summary>
    [Fact]
    public void Render_SlideLevelPictureFillBackground_PaintsEmbeddedImageAcrossFullSlide()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string pictureBgPrXml = """<p:bgPr><a:blipFill><a:blip r:embed="rId2"/></a:blipFill><a:effectLst/></p:bgPr>""";
        using var stream = BuildRenderPackage(
            spTreeInnerXml: string.Empty, slideBackgroundXml: pictureBgPrXml,
            media: ("png", "image/png", pngBytes));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves the real-world-corpus crash is fixed: a shape using
    ///     <c>&lt;a:prstGeom prst="curvedUpArrow"/&gt;</c> (previously unsupported, throwing
    ///     <see cref="PptxUnsupportedFeatureException"/> for the entire slide) renders without
    ///     throwing, and paints ink (not merely the unpainted background) within its own shape
    ///     rectangle.
    /// </summary>
    [Fact]
    public void Render_CurvedUpArrowShape_RendersWithoutThrowingAndPaintsInk()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="2" name="CurvedUpArrow"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="curvedUpArrow"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        var paintedSomeInk = false;
        for (var y = 0; y < 100 && !paintedSomeInk; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                if (surface[x, y] == new Rgba32(255, 0, 0, 255))
                {
                    paintedSomeInk = true;
                    break;
                }
            }
        }

        Assert.True(paintedSomeInk, "curvedUpArrow shape should have painted at least one red pixel.");
    }

    // --- Group transform composition ------------------------------------------------------------

    /// <summary>Proves a nested group's own transform composes with its parent's, placing a child shape at the expected final surface location.</summary>
    [Fact]
    public void Render_NestedGroup_ComposesChildTransformIntoExpectedSurfaceLocation()
    {
        const string spTreeInnerXml =
            """
            <p:grpSp>
              <p:nvGrpSpPr><p:cNvPr id="2" name="Group"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
              <p:grpSpPr>
                <a:xfrm>
                  <a:off x="4572000" y="0"/><a:ext cx="4572000" cy="6858000"/>
                  <a:chOff x="0" y="0"/><a:chExt cx="4572000" cy="6858000"/>
                </a:xfrm>
              </p:grpSpPr>
              <p:sp>
                <p:nvSpPr><p:cNvPr id="3" name="Inner"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
                <p:spPr>
                  <a:xfrm><a:off x="0" y="0"/><a:ext cx="4572000" cy="6858000"/></a:xfrm>
                  <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                  <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
                </p:spPr>
              </p:sp>
            </p:grpSp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        // The group occupies the slide's right half (offset by half the slide width); its inner
        // shape, spanning the full group child extent, therefore paints only the right half.
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[75, 50]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[25, 50]);
    }

    /// <summary>Proves two independently-nested groups each resolve and compose their own child transform correctly.</summary>
    [Fact]
    public void Render_DoublyNestedGroups_EachComposeOwnChildTransform()
    {
        const string spTreeInnerXml =
            """
            <p:grpSp>
              <p:nvGrpSpPr><p:cNvPr id="2" name="Outer"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
              <p:grpSpPr>
                <a:xfrm>
                  <a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/>
                  <a:chOff x="0" y="0"/><a:chExt cx="2000000" cy="2000000"/>
                </a:xfrm>
              </p:grpSpPr>
              <p:grpSp>
                <p:nvGrpSpPr><p:cNvPr id="3" name="Inner"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
                <p:grpSpPr>
                  <a:xfrm>
                    <a:off x="1000000" y="1000000"/><a:ext cx="1000000" cy="1000000"/>
                    <a:chOff x="0" y="0"/><a:chExt cx="1000000" cy="1000000"/>
                  </a:xfrm>
                </p:grpSpPr>
                <p:sp>
                  <p:nvSpPr><p:cNvPr id="4" name="Leaf"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
                  <p:spPr>
                    <a:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="1000000"/></a:xfrm>
                    <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                    <a:solidFill><a:srgbClr val="00FF00"/></a:solidFill>
                  </p:spPr>
                </p:sp>
              </p:grpSp>
            </p:grpSp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        // Outer group: child space (0,0)-(2,000,000, 2,000,000) maps to the full slide
        // (9,144,000 x 6,858,000). Inner group occupies child-space quadrant
        // (1,000,000..2,000,000, 1,000,000..2,000,000) of that - i.e. its bottom-right quadrant -
        // which the leaf shape fills entirely. Sample a point inside that composed footprint.
        var x = (int)(9144000.0 / 2000000.0 * 1500000.0 / 9144000.0 * 100);
        var y = (int)(6858000.0 / 2000000.0 * 1500000.0 / 6858000.0 * 100);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[Math.Clamp(x, 0, 99), Math.Clamp(y, 0, 99)]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[2, 2]);
    }

    /// <summary>Builds a string of <paramref name="depth"/> nested <c>&lt;p:grpSp&gt;</c> levels, each a 1-to-1 identity transform, wrapping an innermost freeform <c>&lt;p:sp&gt;</c> leaf.</summary>
    private static string BuildNestedGroupShapeTreeXml(int depth)
    {
        const string leaf =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="999" name="Leaf"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
              </p:spPr>
            </p:sp>
            """;

        var xml = leaf;
        for (var i = 0; i < depth; i++)
        {
            xml =
                $"""
                <p:grpSp>
                  <p:nvGrpSpPr><p:cNvPr id="{i + 2}" name="Group{i}"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
                  <p:grpSpPr>
                    <a:xfrm>
                      <a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/>
                      <a:chOff x="0" y="0"/><a:chExt cx="9144000" cy="6858000"/>
                    </a:xfrm>
                  </p:grpSpPr>
                  {xml}
                </p:grpSp>
                """;
        }

        return xml;
    }

    /// <summary>
    ///     Regression test for the group-shape-nesting-depth safety limit (see the companion
    ///     code-review finding's bug-fix rationale): a crafted slide whose <c>&lt;p:grpSp&gt;</c>
    ///     chain is nested one level beyond the documented maximum (100) throws
    ///     <see cref="InvalidDataException"/> - not an unrecoverable <see cref="StackOverflowException"/>
    ///     - when opened/rendered through the full public <see cref="PptxDocument"/> pipeline.
    /// </summary>
    [Fact]
    public void Render_GroupNestingExceedsMaxDepth_ThrowsInvalidDataException()
    {
        using var stream = BuildRenderPackage(BuildNestedGroupShapeTreeXml(101));

        Assert.Throws<InvalidDataException>(() =>
        {
            using var document = PptxDocument.Open(stream);
            using var surface = document.Render(0, 100, 100);
        });
    }

    /// <summary>
    ///     Proves a slide whose <c>&lt;p:grpSp&gt;</c> chain is nested exactly at the documented
    ///     maximum depth (100 levels) still renders correctly (no regression at the boundary) -
    ///     each identity-transform group composes to the full slide, so the innermost red leaf
    ///     shape still paints the full surface.
    /// </summary>
    [Fact]
    public void Render_GroupNestingAtMaxDepth_RendersCorrectly()
    {
        using var stream = BuildRenderPackage(BuildNestedGroupShapeTreeXml(100));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    // --- Picture rendering -----------------------------------------------------------------------

    /// <summary>Proves a <c>&lt;p:pic&gt;</c> decodes and composites its embedded image onto the surface at the expected location.</summary>
    [Fact]
    public void Render_Picture_PaintsEmbeddedImageAtExpectedLocation()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, media: ("png", "image/png", pngBytes));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[10, 10]);
    }

    /// <summary>Proves a <c>&lt;p:pic&gt;</c> missing its own <c>&lt;p:blipFill&gt;</c> is skipped silently rather than throwing.</summary>
    [Fact]
    public void Render_PictureMissingBlipFill_SkippedSilently()
    {
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves a <c>&lt;p:pic&gt;</c> declaring <c>&lt;a:prstGeom prst="ellipse"&gt;</c> is
    ///     clipped to the ellipse: a bounding-box corner (well outside the ellipse) remains the
    ///     slide's background color, while the shape's own center paints the embedded image's
    ///     color - this is the confirmed real-world bug (an unclipped full rectangle) this fix
    ///     resolves.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void Render_PictureEllipseGeometry_ClipsImageToEllipticalRegion()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="ellipse"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, media: ("png", "image/png", pngBytes));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        // Well inside the ellipse: the embedded image's own color.
        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[10, 10]);
        // Bounding-box corners, well outside the ellipse: the slide's background color.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[0, 0]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[19, 19]);
    }

    /// <summary>
    ///     Regression guard using the real-world corpus fixture's own exact shape geometry
    ///     (<c>&lt;a:xfrm&gt;</c>/<c>&lt;a:prstGeom prst="ellipse"&gt;</c>/<c>&lt;a:srcRect&gt;</c>/
    ///     red <c>&lt;a:ln&gt;</c> transcribed verbatim from the bug report), rendered at the
    ///     report's own 16:9 slide size (<c>12192000 x 6858000</c> EMU, 1280x720px) - a near-square
    ///     (<c>4678591 x 5053859</c> EMU, ratio ~0.9256) ellipse that the report claimed rendered
    ///     with an unclipped rectangular <em>top</em> while the bottom clipped correctly. A direct
    ///     mask-boundary-trace overlay against the real rendered output (see
    ///     <c>.agent-logs/planning-picture-ellipse-clip-bug-reverify-7c3e1a.md</c>) proved the clip
    ///     mask is in fact pixel-correct and fully symmetric on all four sides - the reported
    ///     asymmetry was a visual illusion caused by the embedded photo's own light background
    ///     color blending into the slide's background near the ellipse's top edge, not a code
    ///     defect. This test asserts all four bounding-box corners (not just one diagonal pair, as
    ///     the pre-existing <see cref="Render_PictureEllipseGeometry_ClipsImageToEllipticalRegion"/>
    ///     does) remain the slide's background color, including a point in the upper quarter of the
    ///     bounding box that sits outside the ellipse's own curve (the specific region the bug
    ///     report claimed was wrongly left unclipped), while the shape's own center still paints
    ///     the embedded image's color.
    /// </summary>
    [Fact]
    public void Render_PictureEllipseGeometry_NearSquareRealWorldAspect_ClipsAllFourBoundingBoxCorners()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill>
                <a:blip r:embed="rId2"/>
                <a:srcRect l="-4697" t="-3319" r="-3698" b="583"/>
              </p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="406259" y="1259164"/><a:ext cx="4678591" cy="5053859"/></a:xfrm>
                <a:prstGeom prst="ellipse"><a:avLst/></a:prstGeom>
                <a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln>
              </p:spPr>
            </p:pic>
            """;

        // The report's own 16:9 presentation <p:sldSz>.
        const float slideWidthEmu = 12192000f;
        const float slideHeightEmu = 6858000f;
        const int renderWidthPx = 1280;
        const int renderHeightPx = 720;

        using var stream = BuildRenderPackage(
            spTreeInnerXml, media: ("png", "image/png", pngBytes),
            slideWidthEmu: slideWidthEmu, slideHeightEmu: slideHeightEmu);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, renderWidthPx, renderHeightPx);

        // Compute the shape's own bounding box in device-pixel space algebraically from its EMU
        // <a:xfrm>, rather than hard-coding magic pixel literals.
        var scaleX = renderWidthPx / slideWidthEmu;
        var scaleY = renderHeightPx / slideHeightEmu;
        const float offXEmu = 406259f;
        const float offYEmu = 1259164f;
        const float extCxEmu = 4678591f;
        const float extCyEmu = 5053859f;
        var bboxLeft = offXEmu * scaleX;
        var bboxTop = offYEmu * scaleY;
        var bboxRight = (offXEmu + extCxEmu) * scaleX;
        var bboxBottom = (offYEmu + extCyEmu) * scaleY;
        var centerX = (bboxLeft + bboxRight) / 2f;
        var centerY = (bboxTop + bboxBottom) / 2f;

        // Sampled a small margin inward from each bounding-box edge, well clear of the clip
        // mask's own anti-aliased boundary.
        const float marginPx = 8f;
        var background = new Rgba32(255, 255, 255, 255);
        var imageColor = new Rgba32(10, 20, 30, 255);

        // All four bounding-box corners - including both top corners, the specific region the
        // bug report claimed was wrongly rendered as an unclipped rectangle.
        Assert.Equal(background, surface[(int)(bboxLeft + marginPx), (int)(bboxTop + marginPx)]);
        Assert.Equal(background, surface[(int)(bboxRight - marginPx), (int)(bboxTop + marginPx)]);
        Assert.Equal(background, surface[(int)(bboxLeft + marginPx), (int)(bboxBottom - marginPx)]);
        Assert.Equal(background, surface[(int)(bboxRight - marginPx), (int)(bboxBottom - marginPx)]);

        // A point in the upper quarter of the bounding box, near its left/right edge (normalized
        // ellipse-local u ~= 0.9, v ~= -0.7; u^2 + v^2 ~= 1.3 > 1, i.e. geometrically outside the
        // ellipse's own curve while still inside the bounding box) - the single assertion most
        // directly aimed at the bug report's literal claim that the top of the shape rendered as
        // an unclipped rectangle.
        var halfWidth = (bboxRight - bboxLeft) / 2f;
        var halfHeight = (bboxBottom - bboxTop) / 2f;
        var upperOutsidePointX = centerX + 0.9f * halfWidth;
        var upperOutsidePointY = centerY - 0.7f * halfHeight;
        Assert.Equal(background, surface[(int)upperOutsidePointX, (int)upperOutsidePointY]);

        // The shape's own center: well inside the ellipse, the embedded image's own color.
        Assert.Equal(imageColor, surface[(int)centerX, (int)centerY]);
    }

    /// <summary>
    ///     Proves the real-world bug report's root cause is fixed: a <c>&lt;p:pic&gt;</c>'s own
    ///     <c>&lt;a:ln&gt;</c> (previously never read or painted at all for any picture - see the
    ///     companion planning report, <c>.agent-logs/planning-picture-ln-stroke-fix-7f2a4d.md</c>)
    ///     now strokes a COMPLETE, correctly-closed outline around the picture's own resolved
    ///     ellipse geometry, using the exact bug-report geometry/stroke transcribed verbatim
    ///     (same <c>&lt;a:xfrm&gt;</c>/<c>&lt;a:prstGeom prst="ellipse"&gt;</c>/red
    ///     <c>&lt;a:ln&gt;</c> as <see cref="Render_PictureEllipseGeometry_NearSquareRealWorldAspect_ClipsAllFourBoundingBoxCorners"/>,
    ///     which remains unchanged and still only proves the separate, already-correct
    ///     image-content clip). Samples all four of the ellipse's own perimeter midpoints (top/
    ///     bottom/left/right-center, not just corners) for the stroke's own red color - a defect
    ///     covering 0% of the perimeter (the confirmed pre-fix state) would fail at all four.
    /// </summary>
    [Fact]
    public void Render_PictureEllipseGeometry_WithRedLnStroke_RendersCompleteClosedEllipseOutline()
    {
        var pngBytes = BuildPngBytes(new Rgba32(250, 240, 220, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill>
                <a:blip r:embed="rId2"/>
                <a:srcRect l="-4697" t="-3319" r="-3698" b="583"/>
              </p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="406259" y="1259164"/><a:ext cx="4678591" cy="5053859"/></a:xfrm>
                <a:prstGeom prst="ellipse"><a:avLst/></a:prstGeom>
                <a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln>
              </p:spPr>
            </p:pic>
            """;

        // The report's own 16:9 presentation <p:sldSz>.
        const float slideWidthEmu = 12192000f;
        const float slideHeightEmu = 6858000f;
        const int renderWidthPx = 1280;
        const int renderHeightPx = 720;

        using var stream = BuildRenderPackage(
            spTreeInnerXml, media: ("png", "image/png", pngBytes),
            slideWidthEmu: slideWidthEmu, slideHeightEmu: slideHeightEmu);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, renderWidthPx, renderHeightPx);

        // Compute the ellipse's own bounding box, and hence its own four perimeter midpoints, in
        // device-pixel space algebraically from its EMU <a:xfrm> - mirroring
        // Render_PictureEllipseGeometry_NearSquareRealWorldAspect_ClipsAllFourBoundingBoxCorners's
        // own algebraic-bbox pattern.
        var scaleX = renderWidthPx / slideWidthEmu;
        var scaleY = renderHeightPx / slideHeightEmu;
        const float offXEmu = 406259f;
        const float offYEmu = 1259164f;
        const float extCxEmu = 4678591f;
        const float extCyEmu = 5053859f;
        var bboxLeft = offXEmu * scaleX;
        var bboxTop = offYEmu * scaleY;
        var bboxRight = (offXEmu + extCxEmu) * scaleX;
        var bboxBottom = (offYEmu + extCyEmu) * scaleY;
        var centerX = (bboxLeft + bboxRight) / 2f;
        var centerY = (bboxTop + bboxBottom) / 2f;

        // Sampled directly on each perimeter midpoint's own exact geometric edge - the default
        // (no explicit "w") PowerPoint stroke width (9525 EMU) is only ~1 device pixel wide at
        // this slide's own ~9525 EMU/pixel scale, so a several-pixel inward margin (as used by
        // the sibling image-clip corner test, which deliberately avoids the stroke band) would
        // overshoot the thin band entirely; mirroring
        // Render_FullSlideScaleEllipseWithNoFillAndLnMissingWidth_RendersThinRingNotSolidDisc's
        // own zero-margin, exact-boundary-pixel sampling at the same stroke-width/scale ratio.
        //
        // A red-dominant check (rather than an exact FF0000 match) tolerates the anti-aliased
        // blend between the stroke's own red and the picture's pale image color immediately
        // beneath it - exactly as that same thin-ring <p:sp> regression test already does for the
        // same reason.
        AssertRedDominant(surface[(int)centerX, (int)bboxTop], "top-center");
        AssertRedDominant(surface[(int)centerX, (int)bboxBottom], "bottom-center");
        AssertRedDominant(surface[(int)bboxLeft, (int)centerY], "left-center");
        AssertRedDominant(surface[(int)bboxRight, (int)centerY], "right-center");
    }

    /// <summary>
    ///     Proves <see cref="PptxDocument.ResolvePictureGeometryPath"/>'s "neither
    ///     <c>&lt;a:prstGeom&gt;</c> nor <c>&lt;a:custGeom&gt;</c>" fallback (the implicit full
    ///     rectangle) is actually used for stroking: a <c>&lt;p:pic&gt;</c> with no geometry child
    ///     at all but a present <c>&lt;a:ln&gt;</c> now strokes a complete rectangle outline around
    ///     its own bounding box - not nothing, as it did before this fix (when <c>RenderPicture</c>
    ///     never read <c>&lt;a:ln&gt;</c> at all, regardless of geometry).
    /// </summary>
    [Fact]
    public void Render_PictureNoPrstGeom_WithLnStroke_StrokesRectangleOutline()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="152400" y="152400"/><a:ext cx="457200" cy="457200"/></a:xfrm>
                <a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln>
              </p:spPr>
            </p:pic>
            """;

        // A deliberately small 1"x1" slide (914400x914400 EMU) rendered at 200x200px (scale:
        // 914400 / 200 = 4572 EMU/pixel), mirroring
        // Render_EllipseWithNoFillAndLnMissingWidthButRecognizedColor_PaintsDefaultWidthStroke's
        // own precedent, so the default 9525 EMU stroke width (~2.08px at this scale) survives
        // anti-aliased rendering as solid, easily-sampled pixels.
        using var stream = BuildRenderPackage(
            spTreeInnerXml, media: ("png", "image/png", pngBytes),
            slideWidthEmu: 914400f, slideHeightEmu: 914400f);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 200, 200);

        // The picture spans x/y in [152400, 609600] EMU (i.e. pixel columns/rows [33.33, 133.33]
        // of 200 at this slide's 4572 EMU/pixel scale) - its own center is pixel (83, 83).
        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[83, 83]);

        // The picture's own top and left edges (pixel row/column 33, its exact geometric
        // boundary) now show the stroke's own red color - proving the "no geometry at all"
        // fallback strokes an actual rectangle, not nothing.
        AssertRedDominant(surface[83, 33], "top edge");
        AssertRedDominant(surface[33, 83], "left edge");

        // Well outside the picture's own bounding box entirely (a corner of the slide) remains
        // the default opaque-white clear.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Asserts <paramref name="pixel"/> is red-dominant (high red, low green/blue channels) -
    ///     tolerant of anti-aliased blending with whatever color sits immediately beneath the
    ///     stroke, mirroring <see cref="Render_FullSlideScaleEllipseWithNoFillAndLnMissingWidth_RendersThinRingNotSolidDisc"/>'s
    ///     own boundary-pixel assertion style.
    /// </summary>
    private static void AssertRedDominant(Rgba32 pixel, string label)
    {
        Assert.True(
            pixel.R > 180 && pixel.G < 120 && pixel.B < 120,
            $"Expected a red-dominant stroke pixel at the {label} position, but got {pixel}.");
    }

    /// <summary>
    ///     Proves a <c>&lt;p:pic&gt;</c> declaring an explicit <c>&lt;a:prstGeom prst="rect"&gt;</c>
    ///     still paints the full, unclipped bounding-box rectangle - strengthens
    ///     <see cref="Render_Picture_PaintsEmbeddedImageAtExpectedLocation"/> (which only samples
    ///     the center) into an explicit no-regression proof by also sampling a bounding-box corner.
    /// </summary>
    [Fact]
    public void Render_PictureRectGeometry_PaintsFullBoundingBoxUnclipped()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, media: ("png", "image/png", pngBytes));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[10, 10]);
        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[0, 0]);
        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[19, 19]);
    }

    /// <summary>
    ///     Proves a <c>&lt;p:pic&gt;</c> whose <c>&lt;p:spPr&gt;</c> declares no
    ///     <c>&lt;a:prstGeom&gt;</c>/<c>&lt;a:custGeom&gt;</c> at all still paints the full,
    ///     unclipped bounding-box rectangle - a defensive, schema-edge-case regression guard (see
    ///     <see cref="PptxDocument.ResolvePictureClipPath"/>'s own remarks).
    /// </summary>
    [Fact]
    public void Render_PictureNoPrstGeom_PaintsFullBoundingBoxUnclipped()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, media: ("png", "image/png", pngBytes));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[10, 10]);
        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[0, 0]);
        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[19, 19]);
    }

    /// <summary>
    ///     Proves a <c>&lt;p:pic&gt;</c> declaring <c>&lt;a:prstGeom prst="roundRect"&gt;</c> is
    ///     clipped to the rounded-rectangle outline: a bounding-box corner (outside the rounded
    ///     corner's radius) remains the slide's background color, while the shape's own center
    ///     still paints the embedded image's color - the task's required "at least one other
    ///     common non-rect preset" case.
    /// </summary>
    [Fact]
    public void Render_PictureRoundRectGeometry_ClipsImageCorners()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="6096000" cy="6096000"/></a:xfrm>
                <a:prstGeom prst="roundRect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;

        // A square slide/shape (rather than the usual 4:3 slide) keeps the roundRect preset's own
        // circular corner arc (radius = min(w,h)/6 in local, pre-transform space) circular in
        // device space too - avoiding the anisotropic x/y scale a non-square slide would otherwise
        // apply to that arc, which would make an exact-corner-pixel sample unreliable.
        using var stream = BuildRenderPackage(
            spTreeInnerXml, media: ("png", "image/png", pngBytes), slideWidthEmu: 6096000f, slideHeightEmu: 6096000f);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        // Well inside the rounded rectangle (its own center): the embedded image's own color.
        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[50, 50]);
        // Well inside the excluded corner nook (radius is 100px/6 ~= 16.7px; sampled well short of
        // the arc itself), outside the rounded corner's own radius: background.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[2, 2]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[97, 97]);
    }

    /// <summary>
    ///     Not a permanent regression guard (the <c>[Fact]</c> tests above already provide those) -
    ///     renders the same ellipse-clipped picture end-to-end through the public
    ///     <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> API and saves it
    ///     to an inspectable PNG file (<c>.agent-logs/pptx-picture-ellipse-clip-repro.png</c>) for
    ///     a human reviewer to open and visually confirm the circular photo-crop effect, mirroring
    ///     <c>PptxTextLayoutTests.cs</c>'s own <c>GeneratePlusMinusDegreeTofuReproPng</c> precedent.
    /// </summary>
    [Fact]
    public void GeneratePictureEllipseClipReproPng()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="ellipse"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, media: ("png", "image/png", pngBytes));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 300, 300);

        var outputDirectory = Path.Join(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".agent-logs");
        outputDirectory = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Join(outputDirectory, "pptx-picture-ellipse-clip-repro.png");

        // Three target-framework test processes may run this test concurrently against the same
        // shared output path - render to a process-unique temp file first (identical content
        // regardless of which TFM wins), then best-effort copy it into place, tolerating (rather
        // than failing on) a transient sharing violation from a sibling process doing the same
        // thing at the same moment.
        var tempPath = Path.Join(outputDirectory, $"{Guid.NewGuid():N}.png.tmp");
        PngCodec.Save(surface, tempPath);
        try
        {
            File.Copy(tempPath, outputPath, overwrite: true);
        }
        catch (IOException)
        {
            // A sibling TFM process is writing/has already written the identical content -
            // nothing further to do here.
        }
        finally
        {
            File.Delete(tempPath);
        }

        Assert.True(File.Exists(outputPath));
    }

    // --- Table rendering --------------------------------------------------------------------------

    /// <summary>Proves a table's resolved cell fill paints across its own cell rectangle via the graphic frame's own direct <c>&lt;p:xfrm&gt;</c>.</summary>
    [Fact]
    public void Render_Table_PaintsCellFillAcrossCellRectangle()
    {
        const string spTreeInnerXml =
            """
            <p:graphicFrame>
              <p:nvGraphicFramePr><p:cNvPr id="2" name="Table"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>
              <p:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></p:xfrm>
              <a:graphic>
                <a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/table">
                  <a:tbl>
                    <a:tblGrid><a:gridCol w="9144000"/></a:tblGrid>
                    <a:tr h="6858000">
                      <a:tc>
                        <a:tcPr><a:solidFill><a:srgbClr val="00FFFF"/></a:solidFill></a:tcPr>
                      </a:tc>
                    </a:tr>
                  </a:tbl>
                </a:graphicData>
              </a:graphic>
            </p:graphicFrame>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(0, 255, 255, 255), surface[25, 25]);
    }

    /// <summary>
    ///     Proves a table cell's own <c>&lt;a:blipFill&gt;</c> picture fill - resolved once at parse
    ///     time (cached inside the slide's shape tree, via <c>ParseTable</c>) rather than freshly
    ///     per <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> call - still
    ///     paints correctly across two separate <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/>
    ///     calls on the same slide, proving the cached, decoded picture <see cref="Surface"/> is
    ///     not disposed after the first call (see <c>PptxDocument.ResolveAndOwnPictureSurface</c>'s
    ///     own remarks for why this one picture-fill path is owned by the document rather than the
    ///     single render call that happens to trigger its first resolution).
    /// </summary>
    [Fact]
    public void Render_TableCellPictureFill_PaintsCorrectlyAcrossRepeatedRenderCalls()
    {
        var pngBytes = BuildPngBytes(new Rgba32(40, 50, 60, 255));
        const string spTreeInnerXml =
            """
            <p:graphicFrame>
              <p:nvGraphicFramePr><p:cNvPr id="2" name="Table"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>
              <p:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></p:xfrm>
              <a:graphic>
                <a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/table">
                  <a:tbl>
                    <a:tblGrid><a:gridCol w="9144000"/></a:tblGrid>
                    <a:tr h="6858000">
                      <a:tc>
                        <a:tcPr><a:blipFill><a:blip r:embed="rId2"/></a:blipFill></a:tcPr>
                      </a:tc>
                    </a:tr>
                  </a:tbl>
                </a:graphicData>
              </a:graphic>
            </p:graphicFrame>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, media: ("png", "image/png", pngBytes));
        using var document = PptxDocument.Open(stream);

        using var firstSurface = document.Render(0, 50, 50);
        using var secondSurface = document.Render(0, 50, 50);

        Assert.Equal(new Rgba32(40, 50, 60, 255), firstSurface[25, 25]);
        Assert.Equal(new Rgba32(40, 50, 60, 255), secondSurface[25, 25]);
    }

    /// <summary>
    ///     Proves a <c>&lt;p:pic&gt;</c>'s own render-time-only decoded picture <see cref="Surface"/>
    ///     (resolved fresh every call, rather than cached - see <c>PptxDocument.ResolveAndTrackPictureSurface</c>'s
    ///     own remarks) still paints correctly across two separate
    ///     <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> calls on the same
    ///     slide, proving disposing each call's own tracked picture surfaces at the end of that
    ///     call does not affect a later, independent call.
    /// </summary>
    [Fact]
    public void Render_Picture_PaintsCorrectlyAcrossRepeatedRenderCalls()
    {
        var pngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        const string spTreeInnerXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, media: ("png", "image/png", pngBytes));
        using var document = PptxDocument.Open(stream);

        using var firstSurface = document.Render(0, 20, 20);
        using var secondSurface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(10, 20, 30, 255), firstSurface[10, 10]);
        Assert.Equal(new Rgba32(10, 20, 30, 255), secondSurface[10, 10]);
    }

    /// <summary>Proves a <c>&lt;p:graphicFrame&gt;</c> missing its own direct <c>&lt;p:xfrm&gt;</c> is skipped silently rather than throwing.</summary>
    [Fact]
    public void Render_GraphicFrameMissingXfrm_SkippedSilently()
    {
        const string spTreeInnerXml =
            """
            <p:graphicFrame>
              <p:nvGraphicFramePr><p:cNvPr id="2" name="Table"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>
              <a:graphic>
                <a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/table">
                  <a:tbl>
                    <a:tblGrid><a:gridCol w="9144000"/></a:tblGrid>
                    <a:tr h="6858000">
                      <a:tc>
                        <a:tcPr><a:solidFill><a:srgbClr val="00FFFF"/></a:solidFill></a:tcPr>
                      </a:tc>
                    </a:tr>
                  </a:tbl>
                </a:graphicData>
              </a:graphic>
            </p:graphicFrame>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[10, 10]);
    }

    // --- Text rendering -------------------------------------------------------------------------

    /// <summary>Proves a non-placeholder shape's own text body paints glyph ink somewhere inside the shape's own rectangle.</summary>
    [Fact]
    public void Render_NonPlaceholderShapeWithText_PaintsGlyphInkInsideShapeRectangle()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="2" name="TextBox 1"/><p:cNvSpPr txBox="1"/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
              <p:txBody>
                <a:bodyPr/>
                <a:p><a:r><a:rPr sz="4400"/><a:t>Hello</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 200, 150);

        var paintedAnyInk = false;
        for (var y = 0; y < 150 && !paintedAnyInk; y++)
        {
            for (var x = 0; x < 200; x++)
            {
                if (surface[x, y] != new Rgba32(255, 255, 255, 255))
                {
                    paintedAnyInk = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyInk, "Expected at least one non-background pixel to be painted for the shape's text.");
    }

    /// <summary>A full-slide text-box shape whose single paragraph is the given raw <c>&lt;a:p&gt;</c> inner content.</summary>
    private static string TextBoxShapeXml(string paragraphInnerXml) =>
        $"""
        <p:sp>
          <p:nvSpPr><p:cNvPr id="2" name="TextBox 1"/><p:cNvSpPr txBox="1"/><p:nvPr/></p:nvSpPr>
          <p:spPr>
            <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
            <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
          </p:spPr>
          <p:txBody>
            <a:bodyPr/>
            <a:p>{paragraphInnerXml}</a:p>
          </p:txBody>
        </p:sp>
        """;

    /// <summary>
    ///     Proves a <c>&lt;a:fld type="slidenum"&gt;</c> field on a single-slide deck's only slide
    ///     renders the slide's own 1-based slide number ("1") - not its cached placeholder text
    ///     (<c>&#8249;#&#8250;</c>) - by asserting the rendered surface is pixel-identical to an
    ///     otherwise-identical shape whose run is a plain <c>&lt;a:r&gt;&lt;a:t&gt;1&lt;/a:t&gt;&lt;/a:r&gt;</c>
    ///     (same <c>&lt;a:rPr&gt;</c> styling), since the substituted field's run style/measurement
    ///     is otherwise identical to a plain run's.
    /// </summary>
    [Fact]
    public void Render_SlideNumberField_SubstitutesOneBasedSlideNumber()
    {
        var fieldShapeXml = TextBoxShapeXml(
            """<a:r><a:rPr sz="4400"/><a:t>Page </a:t></a:r><a:fld type="slidenum" id="{12345678-1234-1234-1234-123456789012}"><a:rPr sz="4400"/><a:t>PLACEHOLDER</a:t></a:fld>""");
        var referenceShapeXml = TextBoxShapeXml(
            """<a:r><a:rPr sz="4400"/><a:t>Page </a:t></a:r><a:r><a:rPr sz="4400"/><a:t>1</a:t></a:r>""");

        using var fieldStream = BuildRenderPackage(fieldShapeXml);
        using var fieldDocument = PptxDocument.Open(fieldStream);
        using var fieldSurface = fieldDocument.Render(0, 200, 150);

        using var referenceStream = BuildRenderPackage(referenceShapeXml);
        using var referenceDocument = PptxDocument.Open(referenceStream);
        using var referenceSurface = referenceDocument.Render(0, 200, 150);

        for (var y = 0; y < 150; y++)
        {
            for (var x = 0; x < 200; x++)
            {
                Assert.Equal(referenceSurface[x, y], fieldSurface[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves the same <c>&lt;a:fld type="slidenum"&gt;</c> field shape, declared identically
    ///     on both slides of a genuine two-slide deck, renders a <em>different</em> slide number
    ///     on each slide ("1" on slide 0, "2" on slide 1) - proving true per-slide substitution
    ///     driven by the slide actually being rendered, not a value hardcoded from slide 1.
    /// </summary>
    [Fact]
    public void Render_SlideNumberFieldOnSecondSlideOfTwo_SubstitutesDifferentSlideNumber()
    {
        var fieldShapeXml = TextBoxShapeXml(
            """<a:fld type="slidenum" id="{12345678-1234-1234-1234-123456789012}"><a:rPr sz="4400"/><a:t>PLACEHOLDER</a:t></a:fld>""");

        using var stream = BuildRenderPackage(fieldShapeXml, additionalSlideSpTreeInnerXmls: [fieldShapeXml]);
        using var document = PptxDocument.Open(stream);
        using var slide1Surface = document.Render(0, 200, 150);
        using var slide2Surface = document.Render(1, 200, 150);

        var referenceOneShapeXml = TextBoxShapeXml("""<a:r><a:rPr sz="4400"/><a:t>1</a:t></a:r>""");
        var referenceTwoShapeXml = TextBoxShapeXml("""<a:r><a:rPr sz="4400"/><a:t>2</a:t></a:r>""");
        using var referenceOneStream = BuildRenderPackage(referenceOneShapeXml);
        using var referenceOneDocument = PptxDocument.Open(referenceOneStream);
        using var referenceOneSurface = referenceOneDocument.Render(0, 200, 150);
        using var referenceTwoStream = BuildRenderPackage(referenceTwoShapeXml);
        using var referenceTwoDocument = PptxDocument.Open(referenceTwoStream);
        using var referenceTwoSurface = referenceTwoDocument.Render(0, 200, 150);

        var slide1MatchesReferenceOne = true;
        var slide2MatchesReferenceTwo = true;
        var slide1MatchesSlide2 = true;
        for (var y = 0; y < 150; y++)
        {
            for (var x = 0; x < 200; x++)
            {
                slide1MatchesReferenceOne &= referenceOneSurface[x, y] == slide1Surface[x, y];
                slide2MatchesReferenceTwo &= referenceTwoSurface[x, y] == slide2Surface[x, y];
                slide1MatchesSlide2 &= slide1Surface[x, y] == slide2Surface[x, y];
            }
        }

        Assert.True(slide1MatchesReferenceOne, "Expected slide 1 (index 0) to render its own 1-based slide number, \"1\".");
        Assert.True(slide2MatchesReferenceTwo, "Expected slide 2 (index 1) to render its own 1-based slide number, \"2\".");
        Assert.False(slide1MatchesSlide2, "Expected slide 1 and slide 2 to render distinct slide numbers, proving genuine per-slide substitution.");
    }

    /// <summary>
    ///     Proves a non-<c>"slidenum"</c> field (e.g. <c>type="datetime1"</c>) is completely
    ///     unaffected by the new substitution: it keeps rendering its cached <c>&lt;a:t&gt;</c>
    ///     text exactly as parsed, matching an otherwise-identical plain-run reference shape.
    /// </summary>
    [Fact]
    public void Render_DateTimeField_KeepsCachedPlaceholderText()
    {
        var fieldShapeXml = TextBoxShapeXml(
            """<a:fld type="datetime1" id="{12345678-1234-1234-1234-123456789012}"><a:rPr sz="4400"/><a:t>1/1/2024</a:t></a:fld>""");
        var referenceShapeXml = TextBoxShapeXml("""<a:r><a:rPr sz="4400"/><a:t>1/1/2024</a:t></a:r>""");

        using var fieldStream = BuildRenderPackage(fieldShapeXml);
        using var fieldDocument = PptxDocument.Open(fieldStream);
        using var fieldSurface = fieldDocument.Render(0, 200, 150);

        using var referenceStream = BuildRenderPackage(referenceShapeXml);
        using var referenceDocument = PptxDocument.Open(referenceStream);
        using var referenceSurface = referenceDocument.Render(0, 200, 150);

        for (var y = 0; y < 150; y++)
        {
            for (var x = 0; x < 200; x++)
            {
                Assert.Equal(referenceSurface[x, y], fieldSurface[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves a plain <c>&lt;a:r&gt;</c> run sharing a paragraph with a
    ///     <c>&lt;a:fld type="slidenum"&gt;</c> field is entirely unaffected by the substitution -
    ///     only the field's own run changes - by comparing against a reference shape whose second
    ///     run is already the expected literal "1" (same style), both runs otherwise identical.
    /// </summary>
    [Fact]
    public void Render_PlainRunAlongsideSlideNumberField_PlainRunTextUnaffected()
    {
        var fieldShapeXml = TextBoxShapeXml(
            """<a:r><a:rPr sz="4400"/><a:t>Slide </a:t></a:r><a:fld type="slidenum" id="{12345678-1234-1234-1234-123456789012}"><a:rPr sz="4400"/><a:t>PLACEHOLDER</a:t></a:fld>""");
        var referenceShapeXml = TextBoxShapeXml(
            """<a:r><a:rPr sz="4400"/><a:t>Slide </a:t></a:r><a:r><a:rPr sz="4400"/><a:t>1</a:t></a:r>""");

        using var fieldStream = BuildRenderPackage(fieldShapeXml);
        using var fieldDocument = PptxDocument.Open(fieldStream);
        using var fieldSurface = fieldDocument.Render(0, 200, 150);

        using var referenceStream = BuildRenderPackage(referenceShapeXml);
        using var referenceDocument = PptxDocument.Open(referenceStream);
        using var referenceSurface = referenceDocument.Render(0, 200, 150);

        for (var y = 0; y < 150; y++)
        {
            for (var x = 0; x < 200; x++)
            {
                Assert.Equal(referenceSurface[x, y], fieldSurface[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves a placeholder shape's own text content is read from the slide-level shape itself,
    ///     not from the matched layout placeholder (which declares different text, never used as
    ///     content, only as a styling-match target) - a layout placeholder supplies styling only.
    /// </summary>
    [Fact]
    public void Render_PlaceholderShape_ReadsTextFromSlideLevelShapeNotLayout()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="title" idx="1"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
              <p:txBody>
                <a:bodyPr/>
                <a:p><a:r><a:rPr sz="4400"/><a:t>Slide Title</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;
        const string layoutPlaceholderXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title Placeholder"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="title" idx="1"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr/>
              <p:txBody>
                <a:bodyPr/>
                <a:p><a:r><a:t>Layout placeholder text (never rendered as content)</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, layoutPlaceholderXml: layoutPlaceholderXml);
        using var document = PptxDocument.Open(stream);

        // Rendering must complete without error and paint glyph ink for the slide-level shape's
        // own text content, proving placeholder text is read from the slide level, not pulled
        // from the matched layout placeholder shape used only as a styling-match target.
        using var surface = document.Render(0, 200, 150);

        var paintedAnyInk = false;
        for (var y = 0; y < 150 && !paintedAnyInk; y++)
        {
            for (var x = 0; x < 200; x++)
            {
                if (surface[x, y] != new Rgba32(255, 255, 255, 255))
                {
                    paintedAnyInk = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyInk, "Expected the slide-level placeholder shape's own text to paint glyph ink.");
    }

    /// <summary>
    ///     Proves a placeholder shape whose own <c>&lt;p:spPr/&gt;</c> is present but empty (no
    ///     <c>&lt;a:xfrm&gt;</c>, no <c>&lt;a:prstGeom&gt;</c>/<c>&lt;a:custGeom&gt;</c> - relying
    ///     entirely on its matched layout placeholder for position/size/geometry, exactly as real-
    ///     world (non-PowerPoint-authored) <c>.pptx</c> generators commonly emit) still renders and
    ///     paints visible content, rather than being silently skipped (an empty-but-present
    ///     <c>&lt;p:spPr/&gt;</c> must not "win" the slide-vs-layout-vs-master fallback chain the
    ///     way it does for fill/line, which this project deliberately does not resolve past the
    ///     first present element - geometry/position, unlike fill/line, has no graceful "absent
    ///     means no-op" behavior, so failing to walk past an empty element here would either skip
    ///     the shape outright or throw).
    /// </summary>
    [Fact]
    public void Render_PlaceholderShapeWithEmptySpPr_InheritsXfrmAndGeometryFromLayout()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="title" idx="1"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr/>
              <p:txBody>
                <a:bodyPr/>
                <a:p><a:r><a:rPr sz="4400"/><a:t>Slide Title</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;
        const string layoutPlaceholderXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title Placeholder"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="title" idx="1"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
              <p:txBody>
                <a:bodyPr/>
                <a:p><a:r><a:t>Layout placeholder text (never rendered as content)</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, layoutPlaceholderXml: layoutPlaceholderXml);
        using var document = PptxDocument.Open(stream);

        // Rendering must complete without error (no skip, no InvalidDataException from unresolved
        // geometry) and paint glyph ink for the slide-level shape's own text content, proving both
        // <a:xfrm> and <a:prstGeom> were inherited from the matched layout placeholder past the
        // slide's own empty <p:spPr/>.
        using var surface = document.Render(0, 200, 150);

        var paintedAnyInk = false;
        for (var y = 0; y < 150 && !paintedAnyInk; y++)
        {
            for (var x = 0; x < 200; x++)
            {
                if (surface[x, y] != new Rgba32(255, 255, 255, 255))
                {
                    paintedAnyInk = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyInk, "Expected the placeholder's inherited geometry/position to allow its own text to paint glyph ink.");
    }

    /// <summary>
    ///     Proves a ctrTitle placeholder whose slide-level <c>&lt;a:lstStyle/&gt;</c> is present but
    ///     empty (no level-override child - the exact shape reported from a real-world deck)
    ///     resolves its run's effective font size from the idx-matched layout
    ///     placeholder's own <c>&lt;a:lstStyle&gt;</c>/<c>&lt;a:lvl1pPr&gt;</c>/<c>&lt;a:defRPr
    ///     sz="6000"&gt;</c> (60pt), not the master's <c>&lt;p:titleStyle&gt;</c> fallback (28pt) -
    ///     the exact pre-fix symptom magnitude described in the bug report.
    /// </summary>
    [Fact]
    public void ResolveEffectiveRunProperties_CtrTitlePlaceholderWithEmptySlideLstStyle_ResolvesLayoutDefRPrSizeNotMasterTitleStyleFallback()
    {
        const string masterTxStylesXml =
            """
            <p:titleStyle><a:lvl1pPr><a:defRPr sz="2800"/></a:lvl1pPr></p:titleStyle>
            """;
        const string layoutPlaceholderXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title Placeholder"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="ctrTitle" hasCustomPrompt="1"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="685800" y="2130425"/><a:ext cx="7772400" cy="2259013"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
              <p:txBody>
                <a:bodyPr anchor="b"/>
                <a:lstStyle><a:lvl1pPr algn="l"><a:defRPr sz="6000"/></a:lvl1pPr></a:lstStyle>
                <a:p><a:r><a:t>Click to edit Master title style</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;

        static string BuildSlideXml(string lstStyleXml) =>
            $"""
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title 1"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="ctrTitle"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr/>
              <p:txBody>
                <a:bodyPr/>
                {lstStyleXml}
                <a:p><a:r><a:rPr lang="en-US"/><a:t>Fluidic Schematics</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;

        using var stream = BuildRenderPackage(BuildSlideXml("<a:lstStyle/>"), masterTxStylesXml, layoutPlaceholderXml);
        using var document = PptxDocument.Open(stream);

        var slide = document.GetSlide(0);
        var layout = document.GetLayout(slide.LayoutPartPath);
        var master = document.GetMaster(layout.MasterPartPath);
        var theme = document.GetTheme(master.ThemePartPath);
        var slidePlaceholder = slide.Placeholders[0];

        var placeholderProperties = PptxDocument.ResolvePlaceholderProperties(
            slidePlaceholder, layout.Placeholders, master.Placeholders, theme, master.TxStyles);

        var txBody = slidePlaceholder.ShapeElement.Element("{http://schemas.openxmlformats.org/presentationml/2006/main}txBody")!;
        var textBody = PptxDocument.ParseTextBody(txBody);
        var paragraph = textBody.Paragraphs[0];
        var run = paragraph.Runs[0];

        var effective = PptxDocument.ResolveEffectiveRunProperties(
            run, paragraph, placeholderProperties, theme,
            placeholderProperties.EffectivePlaceholderType ?? slidePlaceholder.Type);

        Assert.Equal(60f * 12700f, effective.SizeEmu);
    }

    /// <summary>
    ///     End-to-end proof (through the public <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/>
    ///     API) that a ctrTitle placeholder's own empty-but-present <c>&lt;a:lstStyle/&gt;</c> paints
    ///     pixel-for-pixel identical glyph ink to the same placeholder whose <c>&lt;a:lstStyle&gt;</c>
    ///     is omitted entirely - proving the empty element no longer "wins" differently from an
    ///     absent one, and that the layout's real 60pt override is actually painted (not merely
    ///     resolved) in both cases.
    /// </summary>
    [Fact]
    public void Render_CtrTitlePlaceholderWithEmptySlideLstStyle_PaintsIdenticallyToAbsentLstStyle()
    {
        const string masterTxStylesXml =
            """
            <p:titleStyle><a:lvl1pPr><a:defRPr sz="2800"/></a:lvl1pPr></p:titleStyle>
            """;
        const string layoutPlaceholderXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title Placeholder"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="ctrTitle" hasCustomPrompt="1"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="685800" y="2130425"/><a:ext cx="7772400" cy="2259013"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
              <p:txBody>
                <a:bodyPr anchor="b"/>
                <a:lstStyle><a:lvl1pPr algn="l"><a:defRPr sz="6000"/></a:lvl1pPr></a:lstStyle>
                <a:p><a:r><a:t>Click to edit Master title style</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;

        static string BuildSlideXml(string lstStyleXml) =>
            $"""
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title 1"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="ctrTitle"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr/>
              <p:txBody>
                <a:bodyPr/>
                {lstStyleXml}
                <a:p><a:r><a:rPr lang="en-US"/><a:t>Fluidic Schematics</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;

        using var emptyLstStyleStream = BuildRenderPackage(BuildSlideXml("<a:lstStyle/>"), masterTxStylesXml, layoutPlaceholderXml);
        using var emptyLstStyleDocument = PptxDocument.Open(emptyLstStyleStream);
        using var emptyLstStyleSurface = emptyLstStyleDocument.Render(0, 300, 200);

        using var absentLstStyleStream = BuildRenderPackage(BuildSlideXml(string.Empty), masterTxStylesXml, layoutPlaceholderXml);
        using var absentLstStyleDocument = PptxDocument.Open(absentLstStyleStream);
        using var absentLstStyleSurface = absentLstStyleDocument.Render(0, 300, 200);

        var paintedAnyInk = false;
        for (var y = 0; y < 200; y++)
        {
            for (var x = 0; x < 300; x++)
            {
                var emptyPixel = emptyLstStyleSurface[x, y];
                if (emptyPixel != new Rgba32(255, 255, 255, 255))
                {
                    paintedAnyInk = true;
                }

                Assert.Equal(emptyPixel, absentLstStyleSurface[x, y]);
            }
        }

        Assert.True(paintedAnyInk, "Expected the ctrTitle placeholder's inherited 60pt text to paint glyph ink.");
    }

    // --- Argument validation ---------------------------------------------------------------------

    /// <summary>Proves <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> rejects a negative slide index.</summary>
    [Fact]
    public void Render_NegativeSlideIndex_ThrowsArgumentOutOfRangeException()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(-1, 10, 10));
    }

    /// <summary>Proves <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> rejects a slide index at/beyond <see cref="PptxDocument.SlideCount"/>.</summary>
    [Fact]
    public void Render_SlideIndexAtSlideCount_ThrowsArgumentOutOfRangeException()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(1, 10, 10));
    }

    /// <summary>Proves <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> propagates <see cref="Surface"/>'s own non-positive-dimension rejection.</summary>
    [Fact]
    public void Render_NonPositiveWidth_ThrowsArgumentOutOfRangeException()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, 0, 10));
    }

    /// <summary>Proves <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> propagates <see cref="Surface"/>'s own non-positive-dimension rejection for height.</summary>
    [Fact]
    public void Render_NonPositiveHeight_ThrowsArgumentOutOfRangeException()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, 10, 0));
    }

    /// <summary>Proves <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> throws <see cref="ObjectDisposedException"/> once the document has been disposed.</summary>
    [Fact]
    public void Render_DisposedDocument_ThrowsObjectDisposedException()
    {
        var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        var document = PptxDocument.Open(stream);
        document.Dispose();

        Assert.Throws<ObjectDisposedException>(() => document.Render(0, 10, 10));
    }

    /// <summary>Proves <see cref="PptxDocument.Render(int, float, PptxRenderOptions?)"/> rejects a non-positive DPI.</summary>
    [Fact]
    public void Render_Dpi_NonPositiveDpi_ThrowsArgumentOutOfRangeException()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, -96f));
    }

    /// <summary>Proves <see cref="PptxDocument.Render(int, float, PptxRenderOptions?)"/> rejects a non-finite DPI.</summary>
    [Fact]
    public void Render_Dpi_NonFiniteDpi_ThrowsArgumentOutOfRangeException()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, float.PositiveInfinity));
    }

    /// <summary>
    ///     Proves <see cref="PptxDocument.Render(int, float, PptxRenderOptions?)"/> rejects an
    ///     extreme-but-finite DPI whose computed pixel width/height would overflow the narrowing
    ///     cast to <see cref="int"/> or exceed <see cref="Surface.MaxDimension"/>, naming
    ///     <c>dpi</c> (not <c>width</c>/<c>height</c>) as the offending parameter.
    /// </summary>
    [Fact]
    public void Render_Dpi_ExtremeDpiOverflowsPixelDimensions_ThrowsArgumentOutOfRangeException()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        var ex1 = Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, 100000f));
        Assert.Equal("dpi", ex1.ParamName);

        var ex2 = Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, float.MaxValue));
        Assert.Equal("dpi", ex2.ParamName);
    }

    /// <summary>Proves <see cref="PptxDocument.Render(int, float, PptxRenderOptions?)"/> rejects a negative slide index.</summary>
    [Fact]
    public void Render_Dpi_NegativeSlideIndex_ThrowsArgumentOutOfRangeException()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(-1, 96f));
    }

    /// <summary>Proves <see cref="PptxDocument.Render(int, float, PptxRenderOptions?)"/> rejects a slide index at/beyond <see cref="PptxDocument.SlideCount"/>.</summary>
    [Fact]
    public void Render_Dpi_SlideIndexAtSlideCount_ThrowsArgumentOutOfRangeException()
    {
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(1, 96f));
    }

    // --- DPI convenience overload -----------------------------------------------------------------

    /// <summary>
    ///     Proves the DPI overload computes the expected pixel width/height from the slide's own
    ///     EMU size (9,144,000 x 6,858,000 EMU = 10in x 7.5in at 914,400 EMU/inch), preserving the
    ///     slide's own aspect ratio.
    /// </summary>
    [Fact]
    public void Render_DpiOverload_ComputesExpectedPixelDimensionsFromSlideSize()
    {
        using var stream = BuildRenderPackage(RedFullSlideShapeXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 96f);

        // 10in * 96dpi = 960px; 7.5in * 96dpi = 720px.
        Assert.Equal(960, surface.Width);
        Assert.Equal(720, surface.Height);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[480, 360]);
    }

    /// <summary>
    ///     Proves a "Section Header" layout-style title placeholder whose slide-level
    ///     <c>&lt;p:ph idx="0"/&gt;</c> omits <c>type</c> (relying entirely on the idx-matched
    ///     layout placeholder's own <c>type="title"</c>) resolves its run font size from the
    ///     master's <c>&lt;p:titleStyle&gt;</c> (90pt), not from <c>&lt;p:bodyStyle&gt;</c> (28pt) -
    ///     the exact reported real-world regression (CanvasNet previously rendered this
    ///     placeholder's title at roughly 1/3 PowerPoint's own ground-truth size because the
    ///     render pipeline previously passed the slide placeholder's own raw, schema-defaulted
    ///     <c>type</c> ("obj") directly into text-style-bucket selection instead of the
    ///     idx-matched layout placeholder's effective type).
    /// </summary>
    [Fact]
    public void ResolveEffectiveRunProperties_SectionHeaderTitlePlaceholderWithOmittedType_ResolvesMasterTitleStyleNotBodyStyle()
    {
        const string masterTxStylesXml =
            """
            <p:titleStyle><a:lvl1pPr><a:defRPr sz="9000"/></a:lvl1pPr></p:titleStyle>
            <p:bodyStyle><a:lvl1pPr><a:defRPr sz="2800"/></a:lvl1pPr></p:bodyStyle>
            """;
        const string layoutPlaceholderXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title Placeholder"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="title" idx="0"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="1600200"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:sp>
            """;
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph idx="0"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr/>
              <p:txBody>
                <a:bodyPr/>
                <a:p><a:r><a:t>Section Header Title</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, masterTxStylesXml, layoutPlaceholderXml);
        using var document = PptxDocument.Open(stream);

        var slide = document.GetSlide(0);
        var layout = document.GetLayout(slide.LayoutPartPath);
        var master = document.GetMaster(layout.MasterPartPath);
        var theme = document.GetTheme(master.ThemePartPath);

        var slidePlaceholder = slide.Placeholders[0];
        Assert.Equal("obj", slidePlaceholder.Type); // Schema-defaulted, omitted on the slide itself.
        Assert.Null(slidePlaceholder.DeclaredType);

        var placeholderProperties = PptxDocument.ResolvePlaceholderProperties(
            slidePlaceholder, layout.Placeholders, master.Placeholders, theme, master.TxStyles);

        // The effective type must be inherited from the idx-matched layout placeholder ("title"),
        // not the slide's own schema-defaulted "obj".
        Assert.Equal("title", placeholderProperties.EffectivePlaceholderType);

        var txBody = slidePlaceholder.ShapeElement.Element("{http://schemas.openxmlformats.org/presentationml/2006/main}txBody")!;
        var textBody = PptxDocument.ParseTextBody(txBody);
        var paragraph = textBody.Paragraphs[0];
        var run = paragraph.Runs[0];

        // This mirrors exactly what RenderShape passes into ResolveEffectiveRunProperties.
        var effective = PptxDocument.ResolveEffectiveRunProperties(
            run, paragraph, placeholderProperties, theme,
            placeholderProperties.EffectivePlaceholderType ?? slidePlaceholder.Type);

        Assert.Equal(90f * 12700f, effective.SizeEmu);
    }

    /// <summary>
    ///     Proves an attribute-less <c>&lt;a:normAutofit/&gt;</c> on a subtitle placeholder whose
    ///     content genuinely fits its declared box does not over-shrink: the resolved
    ///     <see cref="PptxTextLayout.AppliedFontScale"/> stays at <c>1.0</c> rather than being
    ///     driven toward the shrink loop's floor. This directly tests (and refutes, for this
    ///     scenario) the "subtitle sliver" bug's second hypothesis - that the bounded shrink loop
    ///     itself over-shrinks given correct inputs - documented as confirmed-correct behavior to
    ///     guard against a future regression of this mechanism (see this test class's remarks and
    ///     the companion planning report for the full investigation).
    /// </summary>
    [Fact]
    public void ResolveTextLayout_SubtitlePlaceholderWithAttributeLessNormAutofit_DoesNotOverShrinkContentThatFits()
    {
        const string masterTxStylesXml =
            """
            <p:bodyStyle><a:lvl1pPr><a:defRPr sz="3200"/></a:lvl1pPr></p:bodyStyle>
            """;
        const string layoutPlaceholderXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="3" name="Subtitle Placeholder"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="subTitle" idx="1"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="2000000"/><a:ext cx="9144000" cy="1200000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:sp>
            """;
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="3" name="Subtitle"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="subTitle" idx="1"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr/>
              <p:txBody>
                <a:bodyPr><a:normAutofit/></a:bodyPr>
                <a:p><a:r><a:t>Subtitle</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, masterTxStylesXml, layoutPlaceholderXml);
        using var document = PptxDocument.Open(stream);

        var slide = document.GetSlide(0);
        var layout = document.GetLayout(slide.LayoutPartPath);
        var master = document.GetMaster(layout.MasterPartPath);
        var theme = document.GetTheme(master.ThemePartPath);

        var slidePlaceholder = slide.Placeholders[0];

        var placeholderProperties = PptxDocument.ResolvePlaceholderProperties(
            slidePlaceholder, layout.Placeholders, master.Placeholders, theme, master.TxStyles);

        var txBody = slidePlaceholder.ShapeElement.Element("{http://schemas.openxmlformats.org/presentationml/2006/main}txBody")!;
        var textBody = PptxDocument.ParseTextBody(txBody);

        Assert.NotNull(placeholderProperties.EffectiveXfrmElement);
        var frame = PptxDocument.ResolveShapeFrame(placeholderProperties.EffectiveXfrmElement);

        var layoutResult = PptxDocument.ResolveTextLayout(
            textBody, placeholderProperties, theme,
            placeholderProperties.EffectivePlaceholderType ?? slidePlaceholder.Type,
            frame.WidthEmu, frame.HeightEmu,
            (family, bold, italic) => DemaConsulting.CanvasNet.Fonts.SystemFontCatalog.LoadBundledFallback(bold, italic, bold, italic));

        Assert.Equal(1f, layoutResult.AppliedFontScale);
    }

    /// <summary>
    ///     End-to-end proof (through the public <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/>
    ///     API, not just the internal resolver) that a "Section Header" title placeholder whose
    ///     slide-level <c>&lt;p:ph idx="0"/&gt;</c> omits <c>type</c> paints pixel-for-pixel
    ///     identical glyph ink to the same placeholder declaring its type explicitly
    ///     (<c>type="title"</c>) - both must resolve to the master's <c>&lt;p:titleStyle&gt;</c>
    ///     font size. Before the fix, the omitted-type variant painted visibly smaller (28pt
    ///     <c>&lt;p:bodyStyle&gt;</c>) glyph ink than the explicit-type variant (90pt
    ///     <c>&lt;p:titleStyle&gt;</c>), so the two renders differed.
    /// </summary>
    [Fact]
    public void Render_SectionHeaderTitleWithOmittedType_PaintsIdenticallyToExplicitTitleType()
    {
        const string masterTxStylesXml =
            """
            <p:titleStyle><a:lvl1pPr><a:defRPr sz="9000"/></a:lvl1pPr></p:titleStyle>
            <p:bodyStyle><a:lvl1pPr><a:defRPr sz="2800"/></a:lvl1pPr></p:bodyStyle>
            """;
        const string layoutPlaceholderXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title Placeholder"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="title" idx="0"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="1600200"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:sp>
            """;

        string BuildSlideXml(string phXml) =>
            $"""
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title"/>
                <p:cNvSpPr/>
                <p:nvPr>{phXml}</p:nvPr>
              </p:nvSpPr>
              <p:spPr/>
              <p:txBody>
                <a:bodyPr/>
                <a:p><a:r><a:t>Section Header Title</a:t></a:r></a:p>
              </p:txBody>
            </p:sp>
            """;

        using var omittedTypeStream = BuildRenderPackage(BuildSlideXml("""<p:ph idx="0"/>"""), masterTxStylesXml, layoutPlaceholderXml);
        using var omittedTypeDocument = PptxDocument.Open(omittedTypeStream);
        using var omittedTypeSurface = omittedTypeDocument.Render(0, 300, 160);

        using var explicitTypeStream = BuildRenderPackage(BuildSlideXml("""<p:ph type="title" idx="0"/>"""), masterTxStylesXml, layoutPlaceholderXml);
        using var explicitTypeDocument = PptxDocument.Open(explicitTypeStream);
        using var explicitTypeSurface = explicitTypeDocument.Render(0, 300, 160);

        var paintedAnyInk = false;
        for (var y = 0; y < 160; y++)
        {
            for (var x = 0; x < 300; x++)
            {
                var omittedPixel = omittedTypeSurface[x, y];
                if (omittedPixel != new Rgba32(255, 255, 255, 255))
                {
                    paintedAnyInk = true;
                }

                Assert.Equal(omittedPixel, explicitTypeSurface[x, y]);
            }
        }

        Assert.True(paintedAnyInk, "Expected the title placeholder's text to paint glyph ink.");
    }

    // --- Master/layout non-placeholder decorative shape rendering (Phase 2 Follow-Up) ---------

    /// <summary>
    ///     Builds a two-slide, two-layout, one-master package (presentation -&gt; 2x slide -&gt;
    ///     2x layout -&gt; 1x master -&gt; theme): slide index 0 uses layout 1 (whose own
    ///     <c>&lt;p:spTree&gt;</c> inner content is <paramref name="layout1ShapeTreeXml"/>), slide
    ///     index 1 uses layout 2 (<paramref name="layout2ShapeTreeXml"/>) - both layouts share the
    ///     same, otherwise-empty master. Used by
    ///     <see cref="Render_LayoutNonPlaceholderAutoshape_PaintsOnlyOnSlidesUsingThatLayout"/> to
    ///     prove a layout's own decorative shapes paint only on slides using that specific layout,
    ///     not on sibling slides using a different layout that shares the same master.
    /// </summary>
    private static MemoryStream BuildTwoLayoutTwoSlideRenderPackage(string layout1ShapeTreeXml, string layout2ShapeTreeXml)
    {
        const string contentTypesXml =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml" />
              <Default Extension="xml" ContentType="application/xml" />
            </Types>
            """;

        const string packageRelsXml =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="ppt/presentation.xml" />
            </Relationships>
            """;

        const string presentationXml =
            """
            <p:presentation xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <p:sldSz cx="9144000" cy="6858000"/>
              <p:sldIdLst><p:sldId id="256" r:id="rId2"/><p:sldId id="257" r:id="rId3"/></p:sldIdLst>
            </p:presentation>
            """;

        const string presentationRelsXml =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide1.xml" />
              <Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide2.xml" />
            </Relationships>
            """;

        const string emptySpTreeSlideXml =
            """
            <p:sld xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
              <p:cSld>
                <p:spTree/>
              </p:cSld>
            </p:sld>
            """;

        const string slide1RelsXml =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout" Target="../slideLayouts/slideLayout1.xml" />
            </Relationships>
            """;

        const string slide2RelsXml =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout" Target="../slideLayouts/slideLayout2.xml" />
            </Relationships>
            """;

        var layout1Xml =
            $"""
            <p:sldLayout xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
              <p:cSld>
                <p:spTree>{layout1ShapeTreeXml}</p:spTree>
              </p:cSld>
            </p:sldLayout>
            """;

        var layout2Xml =
            $"""
            <p:sldLayout xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
              <p:cSld>
                <p:spTree>{layout2ShapeTreeXml}</p:spTree>
              </p:cSld>
            </p:sldLayout>
            """;

        const string layoutRelsXml =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster" Target="../slideMasters/slideMaster1.xml" />
            </Relationships>
            """;

        const string masterXml =
            """
            <p:sldMaster xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
              <p:cSld>
                <p:spTree/>
              </p:cSld>
              <p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2"/>
              <p:txStyles/>
            </p:sldMaster>
            """;

        const string masterRelsXml =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme" Target="../theme/theme1.xml" />
            </Relationships>
            """;

        const string themeXml =
            """
            <a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="TestTheme">
              <a:themeElements>
                <a:clrScheme name="Test">
                  <a:dk1><a:srgbClr val="101010"/></a:dk1>
                  <a:lt1><a:srgbClr val="F0F0F0"/></a:lt1>
                  <a:dk2><a:srgbClr val="202020"/></a:dk2>
                  <a:lt2><a:srgbClr val="E0E0E0"/></a:lt2>
                  <a:accent1><a:srgbClr val="4472C4"/></a:accent1>
                  <a:accent2><a:srgbClr val="ED7D31"/></a:accent2>
                  <a:accent3><a:srgbClr val="A5A5A5"/></a:accent3>
                  <a:accent4><a:srgbClr val="FFC000"/></a:accent4>
                  <a:accent5><a:srgbClr val="5B9BD5"/></a:accent5>
                  <a:accent6><a:srgbClr val="70AD47"/></a:accent6>
                  <a:hlink><a:srgbClr val="0563C1"/></a:hlink>
                  <a:folHlink><a:srgbClr val="954F72"/></a:folHlink>
                </a:clrScheme>
                <a:fontScheme name="TestFonts">
                  <a:majorFont><a:latin typeface="Calibri Light"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont>
                  <a:minorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont>
                </a:fontScheme>
              </a:themeElements>
            </a:theme>
            """;

        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteTextEntry(archive, "[Content_Types].xml", contentTypesXml);
            WriteTextEntry(archive, "_rels/.rels", packageRelsXml);
            WriteTextEntry(archive, "ppt/presentation.xml", presentationXml);
            WriteTextEntry(archive, "ppt/_rels/presentation.xml.rels", presentationRelsXml);
            WriteTextEntry(archive, "ppt/slides/slide1.xml", emptySpTreeSlideXml);
            WriteTextEntry(archive, "ppt/slides/_rels/slide1.xml.rels", slide1RelsXml);
            WriteTextEntry(archive, "ppt/slides/slide2.xml", emptySpTreeSlideXml);
            WriteTextEntry(archive, "ppt/slides/_rels/slide2.xml.rels", slide2RelsXml);
            WriteTextEntry(archive, "ppt/slideLayouts/slideLayout1.xml", layout1Xml);
            WriteTextEntry(archive, "ppt/slideLayouts/_rels/slideLayout1.xml.rels", layoutRelsXml);
            WriteTextEntry(archive, "ppt/slideLayouts/slideLayout2.xml", layout2Xml);
            WriteTextEntry(archive, "ppt/slideLayouts/_rels/slideLayout2.xml.rels", layoutRelsXml);
            WriteTextEntry(archive, "ppt/slideMasters/slideMaster1.xml", masterXml);
            WriteTextEntry(archive, "ppt/slideMasters/_rels/slideMaster1.xml.rels", masterRelsXml);
            WriteTextEntry(archive, "ppt/theme/theme1.xml", themeXml);
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>A full-slide-sized freeform shape with a solid fill of the given color, as a layout/master decorative shape.</summary>
    private static string FullSlideShapeXml(string name, string hexColor) =>
        $"""
        <p:sp>
          <p:nvSpPr>
            <p:cNvPr id="2" name="{name}"/>
            <p:cNvSpPr/>
            <p:nvPr/>
          </p:nvSpPr>
          <p:spPr>
            <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
            <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
            <a:solidFill><a:srgbClr val="{hexColor}"/></a:solidFill>
          </p:spPr>
        </p:sp>
        """;

    /// <summary>A full-slide-sized freeform shape with a solid fill resolving an <c>&lt;a:schemeClr val="..."/&gt;</c> scheme-color slot name.</summary>
    private static string FullSlideShapeSchemeClrXml(string name, string schemeVal) =>
        $"""
        <p:sp>
          <p:nvSpPr>
            <p:cNvPr id="2" name="{name}"/>
            <p:cNvSpPr/>
            <p:nvPr/>
          </p:nvSpPr>
          <p:spPr>
            <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
            <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
            <a:solidFill><a:schemeClr val="{schemeVal}"/></a:solidFill>
          </p:spPr>
        </p:sp>
        """;

    /// <summary>
    ///     Proves a slide's own <c>&lt;p:clrMapOvr&gt;/&lt;a:overrideClrMapping&gt;</c> is
    ///     consulted when resolving a shape's <c>&lt;a:schemeClr val="bg1"/&gt;</c> fill: without
    ///     the fix, <c>bg1</c> is hardcoded to the theme's <c>Light1</c> slot regardless of any
    ///     slide-level override; with the fix, an inverted color map (<c>bg1 -&gt; dk1</c>) makes
    ///     the same shape resolve to the theme's <c>Dark1</c> slot instead.
    /// </summary>
    [Fact]
    public void Render_SlideClrMapOvrInvertsBg1_SchemeClrFillResolvesToOverriddenSlotNotHardcodedAlias()
    {
        var shapeXml = FullSlideShapeSchemeClrXml("Bg1Shape", "bg1");
        const string invertedClrMapOvr = """<a:overrideClrMapping bg1="dk1" tx1="lt1" bg2="dk2" tx2="lt2"/>""";
        using var stream = BuildRenderPackage(shapeXml, slideClrMapOvrXml: invertedClrMapOvr);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        // The test theme's Dark1 slot is 101010 (see BuildRenderPackage's own themeXml) - without
        // the clrMap/clrMapOvr fix, this would instead sample Light1 (F0F0F0).
        Assert.Equal(new Rgba32(0x10, 0x10, 0x10, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves that, absent any <c>&lt;p:clrMapOvr&gt;</c>, a shape's <c>&lt;a:schemeClr
    ///     val="bg1"/&gt;</c> fill still resolves through the master's own (identity) <c>&lt;p:clrMap&gt;</c>
    ///     to <c>Light1</c>, preserving this unit's pre-existing baseline behavior.
    /// </summary>
    [Fact]
    public void Render_NoClrMapOvr_SchemeClrFillResolvesToMasterColorMapDefault()
    {
        var shapeXml = FullSlideShapeSchemeClrXml("Bg1Shape", "bg1");
        using var stream = BuildRenderPackage(shapeXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(0xF0, 0xF0, 0xF0, 255), surface[10, 10]);
    }

    /// <summary>A full-slide-sized freeform shape with a <c>&lt;p:style&gt;</c> declaring the given <c>&lt;a:fillRef&gt;</c>/<c>&lt;a:lnRef&gt;</c> inner XML, and optionally an explicit <c>&lt;a:solidFill&gt;</c>/<c>&lt;a:ln&gt;</c> of its own.</summary>
    private static string FullSlideShapeStyleRefXml(
        string name, string fillRefXml = "", string lnRefXml = "", string? explicitFillHexColor = null, string explicitLnXml = "",
        string xfrmXml = """<a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>""") =>
        $"""
        <p:sp>
          <p:nvSpPr>
            <p:cNvPr id="2" name="{name}"/>
            <p:cNvSpPr/>
            <p:nvPr/>
          </p:nvSpPr>
          <p:spPr>
            {xfrmXml}
            <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
            {(explicitFillHexColor is not null ? $"""<a:solidFill><a:srgbClr val="{explicitFillHexColor}"/></a:solidFill>""" : string.Empty)}
            {explicitLnXml}
          </p:spPr>
          <p:style>
            {fillRefXml}
            {lnRefXml}
          </p:style>
        </p:sp>
        """;

    /// <summary>
    ///     Proves a shape declaring only a <c>&lt;p:style&gt;/&lt;a:fillRef idx="1"/&gt;</c> shape-style
    ///     reference (no explicit <c>&lt;p:spPr&gt;</c> fill at all) resolves its fill entirely from
    ///     the theme's <c>&lt;a:fmtScheme&gt;/&lt;a:fillStyleLst&gt;</c>, substituting the
    ///     <c>&lt;a:fillRef&gt;</c>'s own color child for the matched entry's <c>phClr</c> token -
    ///     the direct regression test for the user-reported "Shape Styles gallery" symptom.
    /// </summary>
    [Fact]
    public void Render_ShapeWithOnlyStyleFillRefNoExplicitSpPrFill_RendersResolvedTintedAccentColor()
    {
        const string fillRefXml = """<a:fillRef idx="1"><a:srgbClr val="FF00FF"/></a:fillRef>""";
        const string fillStyleListXml = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:srgbClr val="111111"/></a:solidFill><a:solidFill><a:srgbClr val="222222"/></a:solidFill>""";
        var shapeXml = FullSlideShapeStyleRefXml("StyleFillShape", fillRefXml: fillRefXml);
        using var stream = BuildRenderPackage(shapeXml, themeFillStyleListXml: fillStyleListXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(0xFF, 0x00, 0xFF, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves an explicit <c>&lt;a:solidFill&gt;</c> on a shape's own <c>&lt;p:spPr&gt;</c>
    ///     always wins over its own <c>&lt;p:style&gt;/&lt;a:fillRef&gt;</c>, even when both are
    ///     present on the same shape.
    /// </summary>
    [Fact]
    public void Render_ShapeWithBothExplicitSpPrFillAndStyleFillRef_ExplicitFillWins()
    {
        const string fillRefXml = """<a:fillRef idx="1"><a:srgbClr val="FF00FF"/></a:fillRef>""";
        const string fillStyleListXml = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:srgbClr val="111111"/></a:solidFill><a:solidFill><a:srgbClr val="222222"/></a:solidFill>""";
        var shapeXml = FullSlideShapeStyleRefXml("StyleFillShape", fillRefXml: fillRefXml, explicitFillHexColor: "00FF00");
        using var stream = BuildRenderPackage(shapeXml, themeFillStyleListXml: fillStyleListXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(0x00, 0xFF, 0x00, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves a shape declaring only a <c>&lt;p:style&gt;/&lt;a:lnRef idx="1"/&gt;</c> shape-style
    ///     reference (no explicit <c>&lt;a:ln&gt;</c> at all) resolves its stroke entirely from the
    ///     theme's <c>&lt;a:fmtScheme&gt;/&lt;a:lnStyleLst&gt;</c>, substituting the
    ///     <c>&lt;a:lnRef&gt;</c>'s own color child for the matched entry's <c>phClr</c> token.
    /// </summary>
    [Fact]
    public void Render_ShapeWithOnlyStyleLnRefNoExplicitLn_RendersResolvedStrokeColor()
    {
        const string lnRefXml = """<a:lnRef idx="1"><a:srgbClr val="FF00FF"/></a:lnRef>""";
        const string lnStyleListXml =
            """
            <a:ln w="900000"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>
            <a:ln w="100000"><a:solidFill><a:srgbClr val="111111"/></a:solidFill></a:ln>
            <a:ln w="100000"><a:solidFill><a:srgbClr val="222222"/></a:solidFill></a:ln>
            """;
        const string fillRefXml = """<a:fillRef idx="0"/>""";
        const string xfrmXml = """<a:xfrm><a:off x="914400" y="685800"/><a:ext cx="7315200" cy="5486400"/></a:xfrm>""";
        var shapeXml = FullSlideShapeStyleRefXml("StyleLnShape", fillRefXml: fillRefXml, lnRefXml: lnRefXml, xfrmXml: xfrmXml);
        using var stream = BuildRenderPackage(shapeXml, themeLnStyleListXml: lnStyleListXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 200, 200);

        // The lnRef-resolved stroke (900000 EMU wide, centered on the shape's inset top edge at
        // y=685800 EMU, i.e. pixel row 20 of 200) is thick enough to fully cover several pixel
        // rows either side of its centerline - sampled well away from any corner so only this one
        // edge's stroke band (not an adjacent edge's) can contribute to the sampled pixel.
        Assert.Equal(new Rgba32(0xFF, 0x00, 0xFF, 255), surface[100, 20]);
    }

    /// <summary>
    ///     Proves a present <c>&lt;a:ln&gt;</c> (even with no recognized fill child of its own)
    ///     always wins over a shape's own <c>&lt;p:style&gt;/&lt;a:lnRef&gt;</c> - only a fully
    ///     absent <c>&lt;a:ln&gt;</c> falls back to it.
    /// </summary>
    [Fact]
    public void Render_ShapeWithExplicitLnNoFillAndStyleLnRef_ExplicitLnWins()
    {
        const string lnRefXml = """<a:lnRef idx="1"><a:srgbClr val="FF00FF"/></a:lnRef>""";
        const string lnStyleListXml =
            """
            <a:ln w="900000"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>
            <a:ln w="100000"><a:solidFill><a:srgbClr val="111111"/></a:solidFill></a:ln>
            <a:ln w="100000"><a:solidFill><a:srgbClr val="222222"/></a:solidFill></a:ln>
            """;
        const string fillRefXml = """<a:fillRef idx="0"/>""";
        const string explicitLnXml = """<a:ln w="900000"><a:noFill/></a:ln>""";
        const string xfrmXml = """<a:xfrm><a:off x="914400" y="685800"/><a:ext cx="7315200" cy="5486400"/></a:xfrm>""";
        var shapeXml = FullSlideShapeStyleRefXml("StyleLnShape", fillRefXml: fillRefXml, lnRefXml: lnRefXml, explicitLnXml: explicitLnXml, xfrmXml: xfrmXml);
        using var stream = BuildRenderPackage(shapeXml, themeLnStyleListXml: lnStyleListXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 200, 200);

        // The explicit <a:ln><a:noFill/></a:ln> wins - no stroke paints, leaving the default
        // opaque-white clear at the same pixel the lnRef's own stroke would otherwise have
        // fully covered (see the sibling fact above).
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[100, 20]);
    }

    /// <summary>
    ///     Proves the fix for the reported bug: a present <c>&lt;a:ln&gt;</c> that declares a
    ///     width but no recognized fill-definition child of its own (<c>&lt;a:ln w="76200"/&gt;</c>,
    ///     the exact reported construct) keeps its own, narrower width but defers its color to the
    ///     shape's own <c>&lt;p:style&gt;/&lt;a:lnRef&gt;</c> - it no longer silently resolves to
    ///     "no stroke" (the pre-fix behavior), and it does not merge the style's own, much wider
    ///     line width either.
    /// </summary>
    [Fact]
    public void Render_ShapeWithLnWidthOnlyNoFillChildAndStyleLnRef_UsesOwnWidthAndStyleColor()
    {
        const string lnRefXml = """<a:lnRef idx="1"><a:srgbClr val="FF00FF"/></a:lnRef>""";
        const string lnStyleListXml =
            """
            <a:ln w="900000"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>
            <a:ln w="100000"><a:solidFill><a:srgbClr val="111111"/></a:solidFill></a:ln>
            <a:ln w="100000"><a:solidFill><a:srgbClr val="222222"/></a:solidFill></a:ln>
            """;
        const string fillRefXml = """<a:fillRef idx="0"/>""";
        const string explicitLnXml = """<a:ln w="76200"/>""";
        const string xfrmXml = """<a:xfrm><a:off x="914400" y="685800"/><a:ext cx="7315200" cy="5486400"/></a:xfrm>""";
        var shapeXml = FullSlideShapeStyleRefXml("StyleLnShape", fillRefXml: fillRefXml, lnRefXml: lnRefXml, explicitLnXml: explicitLnXml, xfrmXml: xfrmXml);
        using var stream = BuildRenderPackage(shapeXml, themeLnStyleListXml: lnStyleListXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 200, 200);

        // Directly on the shape's own top edge (y=685800 EMU, pixel row 20 of 200), the stroke
        // paints the style's own magenta color - proving the color fallback fires for a
        // fill-less-but-present <a:ln>.
        Assert.Equal(new Rgba32(0xFF, 0x00, 0xFF, 255), surface[100, 20]);

        // At pixel row 25 - outside the shape's own narrow 76200 EMU-wide stroke band, but well
        // inside where the style's own much wider 900000 EMU stroke would have reached - the
        // pixel is left as the default opaque-white clear, proving width is the shape's own
        // (narrow), never merged in from the style (wide).
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[100, 25]);
    }

    /// <summary>
    ///     Proves the fix for the reported real-world bug: an ellipse shape with
    ///     <c>&lt;a:noFill/&gt;</c> and an <c>&lt;a:ln&gt;</c> that declares only a color (no
    ///     <c>w</c> attribute at all - the exact reported construct) now paints a visible stroke
    ///     at PowerPoint's own default stroke width, instead of rendering completely invisibly
    ///     (the pre-fix behavior, since an absent <c>w</c> used to collapse to the same "no
    ///     stroke" outcome as an explicit <c>w="0"</c>).
    /// </summary>
    /// <remarks>
    ///     Rendered against a deliberately small 1"x1" slide (914400x914400 EMU) at 200x200px
    ///     (scale: <c>914400 / 200 = 4572</c> EMU/pixel) so the new 9525 EMU default stroke width
    ///     (<c>~2.08</c>px at this scale) survives anti-aliased rendering as solid, easily-sampled
    ///     pixels - at the full 9144000 EMU slide width used by every other render test in this
    ///     class, 9525 EMU would be sub-pixel (<c>~0.21</c>px) and not reliably sampled.
    /// </remarks>
    [Fact]
    public void Render_EllipseWithNoFillAndLnMissingWidthButRecognizedColor_PaintsDefaultWidthStroke()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Oval 10"/>
                <p:cNvSpPr/>
                <p:nvPr/>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="152400" y="152400"/><a:ext cx="609600" cy="609600"/></a:xfrm>
                <a:prstGeom prst="ellipse"><a:avLst/></a:prstGeom>
                <a:noFill/>
                <a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml, slideWidthEmu: 914400f, slideHeightEmu: 914400f);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 200, 200);

        // The ellipse spans x/y in [152400, 762000] EMU (center 457200,457200; radius 304800),
        // i.e. pixel columns/rows [33.33, 166.67] of 200 at this slide's 4572 EMU/pixel scale.
        // Sampled directly on the ellipse's own top-edge stroke band (pixel column 100 = the
        // ellipse's horizontal center; pixel row 33 = the ellipse's own top boundary) - a solid
        // red stroke pixel proves the default 9525 EMU width now paints visibly.
        Assert.Equal(new Rgba32(0xFF, 0x00, 0x00, 255), surface[100, 33]);

        // Sampled well inside the ellipse's interior (its own center) - still the default opaque-
        // white clear, proving <a:noFill/> still means no interior fill; this width-only fix does
        // not affect fill resolution at all.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[100, 100]);

        // Sampled well outside the ellipse's own bounding box entirely (a corner of the slide) -
        // also the default opaque-white clear, proving the stroke did not spill far beyond its own
        // narrow (~2px) band.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves the fix for the reported high-priority real-world regression at the ACTUAL scale
    ///     a real-world <c>.pptx</c> file uses: a full-size standard slide
    ///     (<c>9144000x6858000</c> EMU, rendered at <c>960x720</c> - exactly <c>9525</c> EMU/pixel,
    ///     i.e. PowerPoint's own default <c>&lt;a:ln&gt;</c> width), an ellipse (<c>Oval 10</c> in
    ///     the originally reported file) with <c>&lt;a:noFill/&gt;</c> and an <c>&lt;a:ln&gt;</c>
    ///     that declares only a color (no <c>w</c> attribute - PowerPoint's own default width)
    ///     must render as a thin ring - its own center must remain the slide's background color,
    ///     NOT the stroke color - rather than a solid-filled disc.
    /// </summary>
    /// <remarks>
    ///     The existing small-slide/200x200px
    ///     <see cref="Render_EllipseWithNoFillAndLnMissingWidthButRecognizedColor_PaintsDefaultWidthStroke"/>
    ///     test alone does NOT catch this regression: at that small scale, the ellipse's own
    ///     native-EMU-space Bezier curve flattens to far fewer tessellation points (its own radius
    ///     is far smaller in EMU), so the false inner-ring collapse this test guards against never
    ///     triggers there. Only at a realistic, full-size slide's own EMU magnitude (hundreds of
    ///     thousands to low millions of EMU) does <c>StrokeOutliner.BuildClosedSide</c>'s inner-ring
    ///     collapse detector false-positive (before the fix) on the resulting high tessellation
    ///     density, discarding the inner ring entirely and rendering the whole ellipse interior as
    ///     solid stroke - the exact defect reported against the real-world file.
    /// </remarks>
    [Fact]
    public void Render_FullSlideScaleEllipseWithNoFillAndLnMissingWidth_RendersThinRingNotSolidDisc()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Oval 10"/>
                <p:cNvSpPr/>
                <p:nvPr/>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="2667000" y="1524000"/><a:ext cx="3810000" cy="3810000"/></a:xfrm>
                <a:prstGeom prst="ellipse"><a:avLst/></a:prstGeom>
                <a:noFill/>
                <a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 960, 720);

        // The ellipse spans x/y in [2667000, 6477000] EMU (center 4572000,3429000; radius
        // 1905000), i.e. pixel columns/rows [280, 680] of 960x720 at this slide's exact 9525
        // EMU/pixel scale - pixel (480, 360) is therefore the ellipse's own exact center.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[480, 360]);

        // The ellipse's own top boundary (pixel row 160) must show the stroke's red color, not
        // the background - proving the ring itself still paints (this is not simply "nothing
        // rendered at all").
        var boundaryPixel = surface[480, 160];
        Assert.True(
            boundaryPixel.R > 128 && boundaryPixel.G < 128 && boundaryPixel.B < 128,
            $"Expected a red-dominant boundary stroke pixel, but got {boundaryPixel}.");

        // A corner of the slide, well outside the ellipse's own bounding box, remains the default
        // opaque-white clear.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves the same fix applies generally, not only to ellipses: a full-size slide's own
    ///     <c>roundRect</c> shape with <c>&lt;a:noFill/&gt;</c> and a color-only (default-width)
    ///     <c>&lt;a:ln&gt;</c> must also render as a thin outline, not a solid-filled shape - the
    ///     investigation behind this fix confirmed <c>roundRect</c> (enough curved, Bezier-
    ///     flattened tessellation vertices to trigger the same false inner-ring collapse) is
    ///     equally affected, while a plain <c>rect</c> (too few vertices - no curves at all) is
    ///     not.
    /// </summary>
    [Fact]
    public void Render_FullSlideScaleRoundRectWithNoFillAndLnMissingWidth_RendersThinOutlineNotSolidFill()
    {
        const string spTreeInnerXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Rounded Rectangle 10"/>
                <p:cNvSpPr/>
                <p:nvPr/>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="2667000" y="1524000"/><a:ext cx="3810000" cy="3810000"/></a:xfrm>
                <a:prstGeom prst="roundRect"><a:avLst/></a:prstGeom>
                <a:noFill/>
                <a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 960, 720);

        // The shape spans x/y in [2667000, 6477000] EMU (280..680px) at this slide's exact 9525
        // EMU/pixel scale; pixel (480, 360) is comfortably inside its interior, away from the
        // rounded corners' own geometry, and must remain the background color.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[480, 360]);

        // The shape's own top edge (pixel row 160, away from either rounded corner) must show the
        // stroke's red color.
        var boundaryPixel = surface[480, 160];
        Assert.True(
            boundaryPixel.R > 128 && boundaryPixel.G < 128 && boundaryPixel.B < 128,
            $"Expected a red-dominant boundary stroke pixel, but got {boundaryPixel}.");

        // A corner of the slide, well outside the shape's own bounding box, remains the default
        // opaque-white clear.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves a master's own non-placeholder <c>&lt;p:pic&gt;</c> paints on a slide using that
    ///     master even when the slide's own shape tree is empty, and that the picture's embedded-
    ///     image relationship resolves against the <strong>master's own</strong> <c>.rels</c> file
    ///     rather than the slide's - a slide-owned relationship is deliberately given the exact
    ///     same <c>rId2</c> identifier but targets a different (wrong) image, proving the
    ///     <c>ownerPartPath</c> fix (see the companion planning report) is load-bearing and not
    ///     accidentally correct.
    /// </summary>
    [Fact]
    public void Render_MasterNonPlaceholderPicture_PaintsOnEverySlideUsingThatMasterResolvingOwnRels()
    {
        var masterPngBytes = BuildPngBytes(new Rgba32(10, 20, 30, 255));
        var wrongSlidePngBytes = BuildPngBytes(new Rgba32(200, 0, 200, 255));
        const string masterShapeTreeXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="3" name="MasterPic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(
            spTreeInnerXml: string.Empty,
            masterShapeTreeXml: masterShapeTreeXml,
            masterMedia: ("png", "image/png", masterPngBytes),
            media: ("png", "image/png", wrongSlidePngBytes));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        // If RenderPicture incorrectly resolved the master's own <a:blip r:embed="rId2"> against
        // the slide's own .rels (which also declares an rId2, deliberately targeting a different
        // image), this would instead sample the wrong (200, 0, 200) picture.
        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Regression test (see <c>pptx-document.md</c>'s "Phase 2 Follow-Up: SVG-Only Picture
    ///     Blip Rendering" section, mirroring a real-world deck's
    ///     master-logo scenario): a master-owned "SVG-only" <c>&lt;p:pic&gt;</c> (no raster
    ///     <c>r:embed</c>/<c>r:link</c> at all, only a Microsoft SVG extension
    ///     <c>&lt;asvg:svgBlip r:embed="..."/&gt;</c> referencing an <c>.svg</c> media part) now
    ///     actually paints visible pixels on every slide using that master, instead of being
    ///     silently skipped by the master/layout decorative-shape containment.
    /// </summary>
    [Fact]
    public void Render_MasterSvgOnlyLogoPicture_PaintsVisiblePixelsInsteadOfBeingSkipped()
    {
        var svgBytes = Encoding.UTF8.GetBytes(
            """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect width="10" height="10" fill="#0A141E"/></svg>""");
        const string masterShapeTreeXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="3" name="MasterLogo"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill>
                <a:blip>
                  <a:extLst>
                    <a:ext uri="{96DAC541-7B7A-43D3-8B79-37D633B846F1}">
                      <asvg:svgBlip xmlns:asvg="http://schemas.microsoft.com/office/drawing/2016/SVG/main" r:embed="rId2"/>
                    </a:ext>
                  </a:extLst>
                </a:blip>
              </p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(
            spTreeInnerXml: string.Empty,
            masterShapeTreeXml: masterShapeTreeXml,
            masterMedia: ("svg", "image/svg+xml", svgBytes));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        // Previously silently skipped (PptxUnsupportedFeatureException("pptx-image-svg-only", ...)
        // caught by the master/layout containment) - the logo now actually paints.
        Assert.Equal(new Rgba32(10, 20, 30, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves a layout's own decorative, non-placeholder autoshape paints only on slides using
    ///     that specific layout, not on a sibling slide using a different layout that shares the
    ///     same master.
    /// </summary>
    [Fact]
    public void Render_LayoutNonPlaceholderAutoshape_PaintsOnlyOnSlidesUsingThatLayout()
    {
        var layout1ShapeTreeXml = FullSlideShapeXml("LayoutAShape", "00FF00");
        using var stream = BuildTwoLayoutTwoSlideRenderPackage(layout1ShapeTreeXml, layout2ShapeTreeXml: string.Empty);
        using var document = PptxDocument.Open(stream);

        using var surfaceUsingLayout1 = document.Render(0, 20, 20);
        using var surfaceUsingLayout2 = document.Render(1, 20, 20);

        Assert.Equal(new Rgba32(0, 255, 0, 255), surfaceUsingLayout1[10, 10]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surfaceUsingLayout2[10, 10]);
    }

    /// <summary>Proves a slide-level shape paints on top of an overlapping master decorative shape (z-order: slide content on top).</summary>
    [Fact]
    public void Render_MasterAndSlideShapesOverlap_SlideShapePaintsOnTopOfMasterShape()
    {
        var masterShapeTreeXml = FullSlideShapeXml("MasterShape", "FF0000");
        var slideShapeXml = FullSlideShapeXml("SlideShape", "0000FF");
        using var stream = BuildRenderPackage(slideShapeXml, masterShapeTreeXml: masterShapeTreeXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[10, 10]);
    }

    /// <summary>Proves a layout decorative shape paints on top of an overlapping master decorative shape (z-order: layout above master).</summary>
    [Fact]
    public void Render_MasterAndLayoutShapesOverlap_LayoutShapePaintsOnTopOfMasterShape()
    {
        var masterShapeTreeXml = FullSlideShapeXml("MasterShape", "FF0000");
        var layoutShapeXml = FullSlideShapeXml("LayoutShape", "00FF00");
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty, layoutPlaceholderXml: layoutShapeXml, masterShapeTreeXml: masterShapeTreeXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves a non-placeholder master text box (the common "date + slide number" footer box)
    ///     honors its own <c>&lt;a:lstStyle&gt;</c> <c>lvl1pPr/defRPr sz="1200"</c>: a 12pt datetime
    ///     field in a box just wide enough for it stays on one line, pixel-identical to the same
    ///     text with an explicit run size, rather than falling back to the 18pt schema default and
    ///     wrapping to a second line. Synthetic fixture only.
    /// </summary>
    [Fact]
    public void Render_MasterNonPlaceholderTextBoxWithOwnLstStyle_HonorsListStyleFontSize()
    {
        static string FooterShape(string lstStyleXml, string runPropertiesXml) =>
            $$"""
            <p:sp>
              <p:nvSpPr><p:cNvPr id="9" name="Date Box"/><p:cNvSpPr txBox="1"/><p:nvPr userDrawn="1"/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="2594110" cy="365125"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
              <p:txBody>
                <a:bodyPr vert="horz" lIns="91440" tIns="45720" rIns="91440" bIns="45720" rtlCol="0" anchor="t"/>
                <a:lstStyle>{{lstStyleXml}}</a:lstStyle>
                <a:p><a:fld id="{6989146F-CFD6-A24A-9091-F32FF9483642}" type="datetime2">{{runPropertiesXml}}<a:t>Wednesday, September 9, 2026</a:t></a:fld></a:p>
              </p:txBody>
            </p:sp>
            """;

        using var listStyleStream = BuildRenderPackage(
            string.Empty, masterShapeTreeXml: FooterShape("""<a:lvl1pPr algn="r"><a:defRPr sz="1200"/></a:lvl1pPr>""", "<a:rPr lang=\"en-US\"/>"));
        using var listStyleDocument = PptxDocument.Open(listStyleStream);
        using var listStyleSurface = listStyleDocument.Render(0, 400, 300);

        using var referenceStream = BuildRenderPackage(
            string.Empty, masterShapeTreeXml: FooterShape("""<a:lvl1pPr algn="r"/>""", "<a:rPr lang=\"en-US\" sz=\"1200\"/>"));
        using var referenceDocument = PptxDocument.Open(referenceStream);
        using var referenceSurface = referenceDocument.Render(0, 400, 300);

        var inkPixels = 0;
        for (var y = 0; y < 300; y++)
        {
            for (var x = 0; x < 400; x++)
            {
                Assert.Equal(referenceSurface[x, y], listStyleSurface[x, y]);
                if (listStyleSurface[x, y] != listStyleSurface[399, 299])
                {
                    inkPixels++;
                }
            }
        }

        Assert.True(inkPixels > 0, "The footer text must paint.");
    }

    /// <summary>
    ///     Proves a master's own placeholder shape never paints its own prompt content, while a
    ///     sibling non-placeholder decorative shape on the same master still renders normally.
    /// </summary>
    [Fact]
    public void Render_MasterPlaceholderShape_DoesNotRenderItsOwnPromptContent()
    {
        const string masterShapeTreeXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title Placeholder"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="title"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
              </p:spPr>
            </p:sp>
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="3" name="Decorative"/>
                <p:cNvSpPr/>
                <p:nvPr/>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="1000000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="0000FF"/></a:solidFill>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty, masterShapeTreeXml: masterShapeTreeXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        // The master's own title placeholder declares a full-slide red fill - it must never
        // paint, so the bottom-right corner (outside the small decorative shape's own footprint)
        // remains the cleared default white background.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[90, 90]);

        // The master's own non-placeholder decorative shape (small blue rect, top-left corner)
        // still paints normally.
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[1, 1]);
    }

    /// <summary>
    ///     Proves a layout's own placeholder shape never paints its own prompt content, while a
    ///     sibling non-placeholder decorative shape on the same layout still renders normally.
    /// </summary>
    [Fact]
    public void Render_LayoutPlaceholderShape_DoesNotRenderItsOwnPromptContent()
    {
        const string layoutShapeTreeXml =
            """
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="2" name="Title Placeholder"/>
                <p:cNvSpPr/>
                <p:nvPr><p:ph type="title"/></p:nvPr>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
              </p:spPr>
            </p:sp>
            <p:sp>
              <p:nvSpPr>
                <p:cNvPr id="3" name="Decorative"/>
                <p:cNvSpPr/>
                <p:nvPr/>
              </p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="1000000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:solidFill><a:srgbClr val="0000FF"/></a:solidFill>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(spTreeInnerXml: string.Empty, layoutPlaceholderXml: layoutShapeTreeXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 100, 100);

        // The layout's own title placeholder declares a full-slide red fill - it must never
        // paint, so the bottom-right corner (outside the small decorative shape's own footprint)
        // remains the cleared default white background.
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[90, 90]);

        // The layout's own non-placeholder decorative shape (small blue rect, top-left corner)
        // still paints normally.
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[1, 1]);
    }

    /// <summary>
    ///     Regression test (see the companion planning report's bug-fix rationale): a master's own
    ///     non-placeholder <c>&lt;p:pic&gt;</c> referencing an unsupported raster format (an EMF
    ///     vector picture) must be skipped silently - its own <see cref="PptxUnsupportedFeatureException"/>
    ///     must not abort the rest of the render - so the slide's own content still paints
    ///     normally.
    /// </summary>
    [Fact]
    public void Render_MasterNonPlaceholderPictureWithUnsupportedFormat_SkipsThatShapeAndStillRendersSlideContent()
    {
        const string masterShapeTreeXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="3" name="MasterPic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        var slideShapeXml = FullSlideShapeXml("SlideShape", "0000FF");
        using var stream = BuildRenderPackage(
            slideShapeXml,
            masterShapeTreeXml: masterShapeTreeXml,
            masterMedia: ("emf", "image/x-emf", [1, 2, 3, 4]));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        // The master's own broken EMF picture shape was skipped - the slide's own shape still
        // paints over the full slide footprint.
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves a master's own EMF/WMF picture is skipped and reported with
    ///     <see cref="PptxSourcePart.Master"/> in tolerant mode, and that strict mode throws for it:
    ///     containment covers the layout and master shape trees exactly like the slide's own.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Render_MasterMetafilePicture_TolerantReportsMasterSourceStrictThrows(bool strict)
    {
        const string masterShapeTreeXml =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="3" name="MasterPic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(
            FullSlideShapeXml("SlideShape", "0000FF"),
            masterShapeTreeXml: masterShapeTreeXml,
            masterMedia: ("emf", "image/x-emf", [1, 2, 3, 4]));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();
        var options = new PptxRenderOptions { StrictUnsupportedElements = strict, OnElementSkipped = skipped.Add };

        if (strict)
        {
            var ex = Assert.Throws<PptxUnsupportedFeatureException>(() => document.Render(0, 20, 20, options));
            Assert.Equal("pptx-image-metafile", ex.Feature);
            Assert.Empty(skipped);
            return;
        }

        using var surface = document.Render(0, 20, 20, options);

        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[10, 10]);
        var report = Assert.Single(skipped);
        Assert.Equal((PptxSourcePart.Master, PptxElementKind.Picture, "MasterPic", 3, "pptx-image-metafile"),
            (report.Source, report.Kind, report.Name, report.ShapeId, report.Feature));
    }

    /// <summary>
    ///     Regression test (see the companion planning report's parse-time containment fix): a
    ///     master's own <c>&lt;p:graphicFrame&gt;</c> declaring an unsupported (non-table,
    ///     non-chart - here a SmartArt/diagram graphic-frame kind) kind must not abort
    ///     <em>parsing</em> that master - which would otherwise abort
    ///     <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> for every slide
    ///     sharing that master - so the slide's own content still renders normally.
    /// </summary>
    [Fact]
    public void Render_MasterGraphicFrameWithUnsupportedKind_SkipsThatShapeAndStillRendersSlideContent()
    {
        const string masterShapeTreeXml =
            """
            <p:graphicFrame>
              <p:nvGraphicFramePr><p:cNvPr id="3" name="MasterDiagram"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>
              <p:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="1000000"/></p:xfrm>
              <a:graphic>
                <a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/diagram">
                  <a:tbl>
                    <a:tblGrid><a:gridCol w="1000"/></a:tblGrid>
                    <a:tr h="1000"><a:tc/></a:tr>
                  </a:tbl>
                </a:graphicData>
              </a:graphic>
            </p:graphicFrame>
            """;
        var slideShapeXml = FullSlideShapeXml("SlideShape", "0000FF");
        using var stream = BuildRenderPackage(slideShapeXml, masterShapeTreeXml: masterShapeTreeXml);
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        // The master's own unsupported-kind graphic frame was skipped at parse time - the
        // slide's own shape still paints over the full slide footprint.
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Regression test: a <strong>slide's own</strong> <c>&lt;p:pic&gt;</c> referencing an
    ///     EMF/WMF metafile is skipped by default (tolerant mode) - the rest of the slide still
    ///     paints - and the skip is reported via
    ///     <see cref="PptxRenderOptions.OnElementSkipped"/>.
    /// </summary>
    [Theory]
    [InlineData("emf", "image/x-emf")]
    [InlineData("wmf", "image/x-wmf")]
    [InlineData("emf", "IMAGE/X-EMF")]
    public void Render_SlideOwnMetafilePicture_SkipsPictureReportsItAndRendersRestOfSlide(string extension, string contentType)
    {
        var spTreeInnerXml = FullSlideShapeXml("SlideShape", "0000FF") + MetafilePictureXml(0, 0, 4572000, 6858000);
        using var stream = BuildRenderPackage(spTreeInnerXml, media: (extension, contentType, [1, 2, 3, 4]));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, 20, 20, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // The slide's own shape still paints (including under the skipped picture's footprint).
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[10, 10]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[2, 10]);
        var report = Assert.Single(skipped);
        Assert.Equal("pptx-image-metafile", report.Feature);
        Assert.Equal((PptxSourcePart.Slide, PptxElementKind.Picture, "Pic"), (report.Source, report.Kind, report.Name));
    }

    /// <summary>Proves the skip also applies to a metafile picture nested in a group, and renders with default options.</summary>
    [Fact]
    public void Render_MetafilePictureInsideGroup_DefaultOptions_SkipsPictureAndRendersRestOfSlide()
    {
        var groupXml =
            $$"""
            <p:grpSp>
              <p:nvGrpSpPr><p:cNvPr id="9" name="Group"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
              <p:grpSpPr>
                <a:xfrm>
                  <a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/>
                  <a:chOff x="0" y="0"/><a:chExt cx="9144000" cy="6858000"/>
                </a:xfrm>
              </p:grpSpPr>
              {{MetafilePictureXml(0, 0, 4572000, 6858000)}}
            </p:grpSp>
            """;
        using var stream = BuildRenderPackage(FullSlideShapeXml("SlideShape", "0000FF") + groupXml, media: ("emf", "image/x-emf", [1, 2, 3, 4]));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 20, 20);

        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves strict mode keeps throwing <see cref="PptxUnsupportedFeatureException"/> for a
    ///     slide's own metafile picture, without invoking the skip callback.
    /// </summary>
    [Fact]
    public void Render_SlideOwnMetafilePicture_StrictMode_ThrowsPptxUnsupportedFeatureException()
    {
        var spTreeInnerXml = FullSlideShapeXml("SlideShape", "0000FF") + MetafilePictureXml(0, 0, 4572000, 6858000);
        using var stream = BuildRenderPackage(spTreeInnerXml, media: ("emf", "image/x-emf", [1, 2, 3, 4]));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();
        var options = new PptxRenderOptions { StrictUnsupportedElements = true, OnElementSkipped = skipped.Add };

        var ex = Assert.Throws<PptxUnsupportedFeatureException>(() => document.Render(0, 20, 20, options));

        Assert.Equal("pptx-image-metafile", ex.Feature);
        Assert.Empty(skipped);
    }

    /// <summary>
    ///     Proves a slide's own picture with an unsupported non-metafile format is skipped like any
    ///     other unsupported element in tolerant mode, with its own feature code.
    /// </summary>
    [Fact]
    public void Render_SlideOwnPictureWithUnsupportedNonMetafileFormat_TolerantSkipsWithImageFormatFeature()
    {
        using var stream = BuildRenderPackage(MetafilePictureXml(0, 0, 9144000, 6858000), media: ("bin", "application/octet-stream", [1, 2, 3, 4]));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, 20, 20, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Equal("pptx-image-format", Assert.Single(skipped).Feature);
    }

    /// <summary>
    ///     Proves a slide's own picture with an unsupported non-metafile format still throws in
    ///     strict mode.
    /// </summary>
    [Fact]
    public void Render_SlideOwnPictureWithUnsupportedNonMetafileFormat_StrictThrowsPptxUnsupportedFeatureException()
    {
        using var stream = BuildRenderPackage(MetafilePictureXml(0, 0, 9144000, 6858000), media: ("bin", "application/octet-stream", [1, 2, 3, 4]));
        using var document = PptxDocument.Open(stream);

        var ex = Assert.Throws<PptxUnsupportedFeatureException>(
            () => document.Render(0, 20, 20, new PptxRenderOptions { StrictUnsupportedElements = true }));

        Assert.Equal("pptx-image-format", ex.Feature);
    }

    /// <summary>Builds a <c>&lt;p:pic&gt;</c> referencing the slide's <c>rId2</c> media part.</summary>
    private static string MetafilePictureXml(int x, int y, int cx, int cy) =>
        $$"""
        <p:pic>
          <p:nvPicPr><p:cNvPr id="2" name="Pic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
          <p:blipFill><a:blip r:embed="rId2"/></p:blipFill>
          <p:spPr>
            <a:xfrm><a:off x="{{x}}" y="{{y}}"/><a:ext cx="{{cx}}" cy="{{cy}}"/></a:xfrm>
            <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
          </p:spPr>
        </p:pic>
        """;

    // --- SVG picture (asvg:svgBlip) rendering -------------------------------------------------

    private static readonly Rgba32 White = new(255, 255, 255, 255);
    private static readonly Rgba32 Blue = new(0, 0, 255, 255);
    private static readonly Rgba32 Green = new(0, 128, 0, 255);
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    /// <summary>A 400x300 SVG with a blue circle (center 200,150; radius 100) on a transparent background.</summary>
    private const string BlueCircleSvg =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 400 300"><circle cx="200" cy="150" r="100" fill="#0000FF"/></svg>""";

    /// <summary>A 400x300 SVG whose left half is blue and right half is green (<c>#008000</c>).</summary>
    private const string BlueGreenSvg =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 400 300"><rect width="200" height="300" fill="#0000FF"/><rect x="200" width="200" height="300" fill="#008000"/></svg>""";

    /// <summary>
    ///     Builds a full-slide <c>&lt;p:pic&gt;</c> whose blip has the PNG fallback (<c>rId2</c>) and the
    ///     <c>asvg:svgBlip</c> SVG extension (<paramref name="svgRelId"/>, <c>rId3</c> by default).
    /// </summary>
    private static string SvgBlipPictureXml(
        string svgRelId = "rId3", string blipEffectsXml = "", string srcRectXml = "", string xfrmAttributes = "",
        string frameXml = """<a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/>""") =>
        $$"""
        <p:pic>
          <p:nvPicPr><p:cNvPr id="2" name="SvgPic"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
          <p:blipFill>
            <a:blip r:embed="rId2">
              {{blipEffectsXml}}
              <a:extLst>
                <a:ext uri="{96DAC541-7B7A-43D3-8B79-37D633B846F1}">
                  <asvg:svgBlip xmlns:asvg="http://schemas.microsoft.com/office/drawing/2016/SVG/main" r:embed="{{svgRelId}}"/>
                </a:ext>
              </a:extLst>
            </a:blip>
            {{srcRectXml}}
            <a:stretch><a:fillRect/></a:stretch>
          </p:blipFill>
          <p:spPr>
            <a:xfrm {{xfrmAttributes}}>{{frameXml}}</a:xfrm>
            <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
          </p:spPr>
        </p:pic>
        """;

    /// <summary>Builds a package with a solid-red PNG fallback and the given SVG for <see cref="SvgBlipPictureXml"/>.</summary>
    private static MemoryStream BuildSvgBlipPackage(
        string svg, string pictureXml, byte[]? pngBytes = null, bool writeSvgPart = true) =>
        BuildRenderPackage(
            pictureXml,
            media: ("png", "image/png", pngBytes ?? BuildPngBytes(Red)),
            slideSvgMedia: ("svg", "image/svg+xml", Encoding.UTF8.GetBytes(svg)),
            writeSlideSvgMediaPart: writeSvgPart);

    /// <summary>Builds a PNG of a blue disc on white, <paramref name="width"/> x <paramref name="height"/> pixels.</summary>
    private static byte[] BuildLowResolutionDiscPngBytes(int width, int height)
    {
        using var surface = new Surface(width, height);
        var radius = height / 3.0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var dx = x + 0.5 - (width / 2.0);
                var dy = y + 0.5 - (height / 2.0);
                surface[x, y] = (dx * dx) + (dy * dy) <= radius * radius ? Blue : White;
            }
        }

        using var buffer = new MemoryStream();
        PngCodec.Save(surface, buffer);
        return buffer.ToArray();
    }

    /// <summary>Proves a picture with an SVG blip extension draws the SVG, not the (deliberately different) PNG fallback.</summary>
    [Fact]
    public void Render_SvgBlipPicture_DrawsSvgInsteadOfPngFallback()
    {
        using var stream = BuildSvgBlipPackage(BlueCircleSvg, SvgBlipPictureXml());
        using var document = PptxDocument.Open(stream);
        var notes = new List<PptxSkippedElement>();

        using var surface = document.Render(0, 80, 60, new PptxRenderOptions { OnElementSkipped = notes.Add });

        Assert.Equal(Blue, surface[40, 30]);
        Assert.Equal(White, surface[2, 2]);
        Assert.Empty(notes);
    }

    /// <summary>
    ///     Proves the SVG is rendered at the picture's device resolution: at 3x scale the circle's
    ///     edge is exact (pure inside/outside a few pixels from the edge) and anti-aliased on the
    ///     diagonal, where the same deck's low-resolution raster fallback is soft or blocky.
    /// </summary>
    [Fact]
    public void Render_SvgBlipPictureAtThreeTimesScale_IsCrispAtDeviceResolution()
    {
        var lowResolutionPng = BuildLowResolutionDiscPngBytes(20, 15);
        using var svgStream = BuildSvgBlipPackage(BlueCircleSvg, SvgBlipPictureXml(), lowResolutionPng);
        using var document = PptxDocument.Open(svgStream);

        // 3x of the 400x300 SVG: the circle is centered at (600,450) with radius 300.
        using var svg = document.Render(0, 1200, 900);
        using var raster = document.Render(0, 1200, 900, new PptxRenderOptions { PreferSvgPictures = false });

        Assert.Equal(Blue, svg[897, 450]);
        Assert.Equal(White, svg[903, 450]);

        // Along the 45 degree diagonal the edge crosses pixels at fractional coverage: anti-aliased.
        var antialiased = Enumerable.Range(806, 14)
            .Select(x => svg[x, x - 150])
            .Count(p => p != Blue && p != White);
        Assert.InRange(antialiased, 1, 3);

        // The upscaled fallback cannot reproduce the exact edge.
        Assert.NotEqual(Blue, raster[897, 450]);
    }

    /// <summary>Proves the picture's srcRect crop is applied to the SVG (the left half is cropped away).</summary>
    [Fact]
    public void Render_SvgBlipPictureWithSrcRect_CropsTheSvg()
    {
        using var stream = BuildSvgBlipPackage(
            BlueGreenSvg, SvgBlipPictureXml(srcRectXml: """<a:srcRect l="50000"/>"""));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 80, 60);

        Assert.Equal(Green, surface[5, 30]);
        Assert.Equal(Green, surface[75, 30]);
    }

    /// <summary>Proves a horizontal flip of the picture frame mirrors the SVG.</summary>
    [Fact]
    public void Render_SvgBlipPictureWithFlipH_MirrorsTheSvg()
    {
        using var stream = BuildSvgBlipPackage(BlueGreenSvg, SvgBlipPictureXml(xfrmAttributes: """flipH="1" """));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 80, 60);

        Assert.Equal(Green, surface[5, 30]);
        Assert.Equal(Blue, surface[75, 30]);
    }

    /// <summary>Proves <c>a:alphaModFix</c> makes the SVG picture translucent over the slide background.</summary>
    [Fact]
    public void Render_SvgBlipPictureWithAlphaModFix_BlendsWithBackground()
    {
        const string solidBlueSvg =
            """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 400 300"><rect width="400" height="300" fill="#0000FF"/></svg>""";
        using var stream = BuildSvgBlipPackage(
            solidBlueSvg, SvgBlipPictureXml(blipEffectsXml: """<a:alphaModFix amt="50000"/>"""));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 80, 60);

        var pixel = surface[40, 30];
        Assert.InRange(pixel.R, 126, 129);
        Assert.InRange(pixel.G, 126, 129);
        Assert.Equal(255, pixel.B);
    }

    /// <summary>Proves <c>a:alphaModFix</c> also applies to a raster picture (the fallback path).</summary>
    [Fact]
    public void Render_RasterPictureWithAlphaModFix_BlendsWithBackground()
    {
        using var stream = BuildSvgBlipPackage(BlueCircleSvg, SvgBlipPictureXml(blipEffectsXml: """<a:alphaModFix amt="50000"/>"""));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 80, 60, new PptxRenderOptions { PreferSvgPictures = false });

        var pixel = surface[40, 30];
        Assert.Equal(255, pixel.R);
        Assert.InRange(pixel.G, 126, 129);
        Assert.InRange(pixel.B, 126, 129);
    }

    /// <summary>Proves a malformed SVG falls back to the PNG and records a note.</summary>
    [Fact]
    public void Render_SvgBlipPictureWithMalformedSvg_FallsBackToPngAndRecordsNote()
    {
        using var stream = BuildSvgBlipPackage("<svg this is not xml", SvgBlipPictureXml());
        using var document = PptxDocument.Open(stream);
        var notes = new List<PptxSkippedElement>();

        using var surface = document.Render(0, 80, 60, new PptxRenderOptions { OnElementSkipped = notes.Add });

        Assert.Equal(Red, surface[40, 30]);
        Assert.Equal("pptx-svg-picture-fallback", Assert.Single(notes).Feature);
    }

    /// <summary>Proves a missing SVG part and a dangling SVG relationship both fall back to the PNG with a note.</summary>
    [Theory]
    [InlineData(false, "rId3")]
    [InlineData(true, "rId9")]
    public void Render_SvgBlipPictureWithMissingSvg_FallsBackToPngAndRecordsNote(bool writeSvgPart, string svgRelId)
    {
        using var stream = BuildSvgBlipPackage(BlueCircleSvg, SvgBlipPictureXml(svgRelId), writeSvgPart: writeSvgPart);
        using var document = PptxDocument.Open(stream);
        var notes = new List<PptxSkippedElement>();

        using var surface = document.Render(0, 80, 60, new PptxRenderOptions { OnElementSkipped = notes.Add });

        Assert.Equal(Red, surface[40, 30]);
        Assert.Equal("pptx-svg-picture-fallback", Assert.Single(notes).Feature);
    }

    /// <summary>Proves an SVG over the renderer's document-size limit falls back to the PNG with a note.</summary>
    [Fact]
    public void Render_SvgBlipPictureOverSvgSizeLimit_FallsBackToPngAndRecordsNote()
    {
        var oversized = $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 4 3"><!--{new string('x', 5_100_000)}--></svg>""";
        using var stream = BuildSvgBlipPackage(oversized, SvgBlipPictureXml());
        using var document = PptxDocument.Open(stream);
        var notes = new List<PptxSkippedElement>();

        using var surface = document.Render(0, 80, 60, new PptxRenderOptions { OnElementSkipped = notes.Add });

        Assert.Equal(Red, surface[40, 30]);
        Assert.Equal("pptx-svg-picture-fallback", Assert.Single(notes).Feature);
    }

    /// <summary>Proves an SVG using a feature the SVG renderer reports as unsupported falls back to the PNG with a note.</summary>
    [Fact]
    public void Render_SvgBlipPictureWithUnsupportedSvgFeature_FallsBackToPngAndRecordsNote()
    {
        const string textPathSvg =
            """
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 400 300">
              <defs><path id="p" d="M10,150 L390,150"/></defs>
              <text font-size="40"><textPath xlink:href="#p">Curved text</textPath></text>
            </svg>
            """;
        using var stream = BuildSvgBlipPackage(textPathSvg, SvgBlipPictureXml());
        using var document = PptxDocument.Open(stream);
        var notes = new List<PptxSkippedElement>();

        using var surface = document.Render(0, 80, 60, new PptxRenderOptions { OnElementSkipped = notes.Add });

        Assert.Equal(Red, surface[40, 30]);
        var note = Assert.Single(notes);
        Assert.Equal("pptx-svg-picture-fallback", note.Feature);
        Assert.Contains("svg-text-not-drawn", note.Exception.Message);
    }

    /// <summary>Proves <see cref="PptxRenderOptions.PreferSvgPictures"/> = false draws the PNG fallback and records no note.</summary>
    [Fact]
    public void Render_SvgBlipPictureWithPreferSvgPicturesFalse_DrawsPngFallback()
    {
        using var stream = BuildSvgBlipPackage(BlueCircleSvg, SvgBlipPictureXml());
        using var document = PptxDocument.Open(stream);
        var notes = new List<PptxSkippedElement>();

        using var surface = document.Render(
            0, 80, 60, new PptxRenderOptions { PreferSvgPictures = false, OnElementSkipped = notes.Add });

        Assert.Equal(Red, surface[40, 30]);
        Assert.Equal(Red, surface[2, 2]);
        Assert.Empty(notes);
    }

    /// <summary>Proves <see cref="PptxRenderOptions.PreferSvgPictures"/> defaults to true.</summary>
    [Fact]
    public void PptxRenderOptions_PreferSvgPictures_DefaultsToTrue()
    {
        Assert.True(new PptxRenderOptions().PreferSvgPictures);
        Assert.True(PptxRenderOptions.Default.PreferSvgPictures);
    }

    private const string SolidBlueSvg =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 400 300"><rect width="400" height="300" fill="#0000FF"/></svg>""";

    /// <summary>
    ///     Proves the SVG picture work of one render is bounded by a render-wide budget charged before each
    ///     render: the pictures that fit are charged and drawn, the rest fall back to the PNG with a note.
    /// </summary>
    [Fact]
    public void Render_ManySvgBlipPictures_RenderWideBudgetFallsBackForPicturesThatDoNotFit()
    {
        static string Picture(int row) => SvgBlipPictureXml(
            frameXml: $"""<a:off x="0" y="{row * 2286000}"/><a:ext cx="3048000" cy="2286000"/>""");
        using var stream = BuildSvgBlipPackage(SolidBlueSvg, Picture(0) + Picture(1) + Picture(2));
        using var document = PptxDocument.Open(stream);
        var notes = new List<PptxSkippedElement>();
        var charges = new List<long>();

        // Each picture is 40x30 = 1200 pixels at 120x90: two fit in 2500 pixels, the third does not.
        var options = new PptxRenderOptions
        {
            OnElementSkipped = notes.Add,
            SvgPictureBudgetPixels = 2500,
            SvgPictureCharged = charges.Add,
        };

        using var surface = document.Render(0, 120, 90, options);

        Assert.Equal(new long[] { 1200, 1200 }, charges);
        Assert.Equal(Blue, surface[20, 15]);
        Assert.Equal(Blue, surface[20, 45]);
        Assert.Equal(Red, surface[20, 75]);
        var note = Assert.Single(notes);
        Assert.Equal("pptx-svg-picture-fallback", note.Feature);
        Assert.Contains("budget", note.Exception.Message);
    }

    /// <summary>
    ///     Proves the SVG render size never exceeds the per-picture pixel cap or the maximum dimension once
    ///     rounded to whole pixels (a 5000x3750 footprint used to round to 4730x3547 = 16,777,310 pixels).
    /// </summary>
    [Theory]
    [InlineData(5000f, 3750f, 400, 300)]
    [InlineData(4999f, 3749f, 400, 300)]
    [InlineData(6000f, 6000f, 100, 100)]
    [InlineData(20000f, 100f, 400, 300)]
    [InlineData(100f, 20000f, 100, 400)]
    [InlineData(300f, 200f, 400, 300)]
    public void ComputeSvgPictureSize_RoundedSize_StaysWithinPixelCapAndMaxDimension(
        float footprintWidth, float footprintHeight, int aspectWidth, int aspectHeight)
    {
        var frame = new PptxShapeFrame(System.Numerics.Matrix3x2.Identity, footprintWidth, footprintHeight);

        var (width, height) = PptxDocument.ComputeSvgPictureSize(
            srcRect: null, frame, System.Numerics.Matrix3x2.Identity, aspectWidth / (double)aspectHeight);

        Assert.InRange((long)width * height, 1, 16_777_216);
        Assert.InRange(width, 1, Surface.MaxDimension);
        Assert.InRange(height, 1, Surface.MaxDimension);
    }

    /// <summary>Proves a footprint that fits the cap keeps its exact rounded size (nothing is floored).</summary>
    [Fact]
    public void ComputeSvgPictureSize_FootprintWithinCap_IsTheRoundedFootprint()
    {
        var frame = new PptxShapeFrame(System.Numerics.Matrix3x2.Identity, 1200f, 900f);

        var size = PptxDocument.ComputeSvgPictureSize(srcRect: null, frame, System.Numerics.Matrix3x2.Identity, 4 / 3.0);

        Assert.Equal((1200, 900), size);
    }

    /// <summary>Proves an SVG-only picture (no raster fallback) over the render-wide budget fails with the limit error.</summary>
    [Fact]
    public void Render_SvgOnlyPictureOverRenderWideBudget_ThrowsInvalidDataException()
    {
        const string svgOnlyPicture =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="SvgOnly"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill>
                <a:blip>
                  <a:extLst>
                    <a:ext uri="{96DAC541-7B7A-43D3-8B79-37D633B846F1}">
                      <asvg:svgBlip xmlns:asvg="http://schemas.microsoft.com/office/drawing/2016/SVG/main" r:embed="rId3"/>
                    </a:ext>
                  </a:extLst>
                </a:blip>
              </p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(
            svgOnlyPicture, slideSvgMedia: ("svg", "image/svg+xml", Encoding.UTF8.GetBytes(SolidBlueSvg)));
        using var document = PptxDocument.Open(stream);

        var ex = Assert.Throws<InvalidDataException>(
            () => document.Render(0, 80, 60, new PptxRenderOptions { SvgPictureBudgetPixels = 100 }));

        Assert.Contains("budget", ex.Message);
    }

    /// <summary>
    ///     Proves the SVG surface always has the SVG's own aspect ratio (no letterbox bars) and is stretched over the
    ///     frame like a PNG: a portrait frame with a 50 percent left crop of a 4:3 SVG, a full-frame crop, and wide, tall
    ///     and almost-matching frames all paint every pixel of the frame.
    /// </summary>
    [Theory]
    [InlineData("""<a:off x="0" y="0"/><a:ext cx="3048000" cy="4572000"/>""", 80, 120, """<a:srcRect l="50000"/>""")]
    [InlineData("""<a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/>""", 240, 180, """<a:srcRect l="50000"/>""")]
    [InlineData("""<a:off x="0" y="0"/><a:ext cx="9144000" cy="3429000"/>""", 240, 90, "")]
    [InlineData("""<a:off x="0" y="0"/><a:ext cx="3048000" cy="6858000"/>""", 80, 180, "")]
    [InlineData("""<a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/>""", 240, 180, """<a:srcRect t="25000"/>""")]
    public void Render_SvgBlipPictureWithAspectDifferentFromFrame_FillsTheFrameWithoutBars(
        string frameXml, int frameWidth, int frameHeight, string srcRectXml)
    {
        using var stream = BuildSvgBlipPackage(BlueGreenSvg, SvgBlipPictureXml(frameXml: frameXml, srcRectXml: srcRectXml));
        using var document = PptxDocument.Open(stream);

        using var surface = document.Render(0, 240, 180);

        // Every edge pixel of the frame is a solid SVG color (blue or green), never the white background.
        for (var x = 0; x < frameWidth; x++)
        {
            Assert.Contains(surface[x, 0], new[] { Blue, Green });
            Assert.Contains(surface[x, frameHeight - 1], new[] { Blue, Green });
        }

        for (var y = 0; y < frameHeight; y++)
        {
            Assert.Contains(surface[0, y], new[] { Blue, Green });
            Assert.Contains(surface[frameWidth - 1, y], new[] { Blue, Green });
        }
    }

    /// <summary>Proves a frame whose aspect is only slightly off the SVG's (so rounding is not hiding it) has no bars.</summary>
    [Fact]
    public void Render_SvgBlipPictureWithAlmostMatchingAspect_HasNoSubPixelBarAtTheEdges()
    {
        using var stream = BuildSvgBlipPackage(SolidBlueSvg, SvgBlipPictureXml());
        using var document = PptxDocument.Open(stream);

        // 200x149 pixels: 0.7 percent off the SVG's 4:3.
        using var surface = document.Render(0, 200, 149);

        Assert.Equal(Blue, surface[100, 0]);
        Assert.Equal(Blue, surface[100, 148]);
        Assert.Equal(Blue, surface[0, 74]);
        Assert.Equal(Blue, surface[199, 74]);
    }

    /// <summary>Proves an SVG part whose content type is not <c>image/svg+xml</c> is not loaded: PNG fallback plus a note.</summary>
    [Fact]
    public void Render_SvgBlipPictureWithWrongSvgPartContentType_FallsBackToPngAndRecordsNote()
    {
        using var stream = BuildRenderPackage(
            SvgBlipPictureXml(),
            media: ("png", "image/png", BuildPngBytes(Red)),
            slideSvgMedia: ("svg", "application/octet-stream", Encoding.UTF8.GetBytes(BlueCircleSvg)));
        using var document = PptxDocument.Open(stream);
        var notes = new List<PptxSkippedElement>();

        using var surface = document.Render(0, 80, 60, new PptxRenderOptions { OnElementSkipped = notes.Add });

        Assert.Equal(Red, surface[40, 30]);
        var note = Assert.Single(notes);
        Assert.Equal("pptx-svg-picture-fallback", note.Feature);
        Assert.Contains("application/octet-stream", note.Exception.Message);
    }

    /// <summary>Proves an SVG-only picture whose part is not <c>image/svg+xml</c> fails (there is nothing to fall back to).</summary>
    [Fact]
    public void Render_SvgOnlyPictureWithWrongSvgPartContentType_ThrowsInvalidDataException()
    {
        const string svgOnlyPicture =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="2" name="SvgOnly"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill>
                <a:blip>
                  <a:extLst>
                    <a:ext uri="{96DAC541-7B7A-43D3-8B79-37D633B846F1}">
                      <asvg:svgBlip xmlns:asvg="http://schemas.microsoft.com/office/drawing/2016/SVG/main" r:embed="rId3"/>
                    </a:ext>
                  </a:extLst>
                </a:blip>
              </p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(
            svgOnlyPicture, slideSvgMedia: ("svg", "text/plain", Encoding.UTF8.GetBytes(SolidBlueSvg)));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        var ex = Assert.Throws<InvalidDataException>(
            () => document.Render(0, 80, 60, new PptxRenderOptions { StrictUnsupportedElements = true }));
        using var tolerant = document.Render(0, 80, 60, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Contains("text/plain", ex.Message);
        Assert.Equal(("pptx-invalid-data", PptxElementKind.Picture), (Assert.Single(skipped).Feature, skipped[0].Kind));
    }
}
