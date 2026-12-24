using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Unit tests that the size of an SVG drawing that <see cref="CanvasNetViewer.RenderPicture(Stream, ContentLocation, ViewerRenderOptions?)"/>
///     and <see cref="CanvasNetViewer.RenderSvg(Stream, ContentLocation, ViewerRenderOptions?)"/> flatten in memory is the size
///     of the pixel render of the same options (<see cref="CanvasNetViewer.Render(Stream, ContentLocation, ViewerRenderOptions?)"/>):
///     the natural size without a size option, and the scaled size, the aspect-preserving size, or the box with one, and that
///     the SVG text says the same size in its root.
/// </summary>
public class CanvasNetViewerPictureSizeTests
{
    /// <summary>A drawing of 40 by 20 pixels with a viewBox of its own.</summary>
    private const string WithViewBox =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"40\" height=\"20\" viewBox=\"0 0 40 20\">"
        + "<rect width=\"40\" height=\"20\" fill=\"red\"/><image x=\"2\" y=\"2\" width=\"16\" height=\"8\" href=\"shot.png\"/></svg>";

    /// <summary>The same drawing without a viewBox.</summary>
    private const string WithoutViewBox =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"40\" height=\"20\">"
        + "<rect width=\"40\" height=\"20\" fill=\"red\"/><image x=\"2\" y=\"2\" width=\"16\" height=\"8\" href=\"shot.png\"/></svg>";

    /// <summary>
    ///     Gets the sizing options to compare: none, each size option alone, both together, and two scales.
    /// </summary>
    public static TheoryData<int?, int?, double?> Sizing => new()
    {
        { null, null, null },
        { 100, 100, null },
        { 100, 30, null },
        { 100, null, null },
        { null, 60, null },
        { null, null, 2.5 },
        { null, null, 0.5 },
    };

    /// <summary>
    ///     Makes the options of a render.
    /// </summary>
    /// <param name="width">The width, or <see langword="null"/>.</param>
    /// <param name="height">The height, or <see langword="null"/>.</param>
    /// <param name="scale">The scale, or <see langword="null"/>.</param>
    /// <returns>The options with the resolver that holds the linked picture.</returns>
    private static ViewerRenderOptions Options(int? width, int? height, double? scale) =>
        new()
        {
            Width = width,
            Height = height,
            Scale = scale,
            Resources = new MemoryResources().Add("docs/shot.png", PictureFixtures.Png()),
        };

    /// <summary>
    ///     Test that the picture of a drawing has the size of the pixel render of the same options, for each way to ask for
    ///     a size, with and without a viewBox, and that <c>RenderSvg</c> agrees.
    /// </summary>
    /// <param name="width">The width option.</param>
    /// <param name="height">The height option.</param>
    /// <param name="scale">The scale option.</param>
    [Theory]
    [MemberData(nameof(Sizing))]
    public void CanvasNetViewer_RenderPicture_SvgComposition_HasTheSizeOfTheRender(int? width, int? height, double? scale)
    {
        foreach (var drawing in new[] { WithViewBox, WithoutViewBox })
        {
            // Arrange
            var options = Options(width, height, scale);
            var location = ContentLocation.Parse("docs/figure.svg");
            using var image = CanvasNetViewer.Render(PictureFixtures.Stream(PictureFixtures.Bytes(drawing)), location, options);

            // Act
            using var picture = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(PictureFixtures.Bytes(drawing)), location, options);
            var svg = CanvasNetViewer.RenderSvg(PictureFixtures.Stream(PictureFixtures.Bytes(drawing)), location, options);

            // Assert: the picture, the vector result and the pixels say one size, and the text says it as well
            Assert.Equal(ViewerPictureKind.Vector, picture.Kind);
            Assert.Equal((image.Surface.Width, image.Surface.Height), (picture.Width, picture.Height));
            Assert.Equal((picture.Width, picture.Height), (svg.Width, svg.Height));
            Assert.Equal(picture.Svg, svg.Text);
            var root = SvgDocument.Parse(picture.Svg!).Root;
            Assert.NotNull(root.Width);
            Assert.NotNull(root.Height);
            Assert.Equal(picture.Width, (int)root.Width.Value.Value);
            Assert.Equal(picture.Height, (int)root.Height.Value.Value);
        }
    }

    /// <summary>
    ///     Test that the sizes are the ones the options ask for: the natural size, the scale, the aspect-preserving size of one
    ///     dimension, and the box.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgComposition_SizeFollowsTheOptions()
    {
        // Arrange / Act
        (int, int) SizeOf(int? width, int? height, double? scale)
        {
            using var picture = CanvasNetViewer.RenderPicture(
                PictureFixtures.Stream(PictureFixtures.Bytes(WithViewBox)),
                ContentLocation.Parse("docs/figure.svg"),
                Options(width, height, scale));
            return (picture.Width, picture.Height);
        }

        // Assert
        Assert.Equal((40, 20), SizeOf(null, null, null));
        Assert.Equal((100, 100), SizeOf(100, 100, null));
        Assert.Equal((100, 50), SizeOf(100, null, null));
        Assert.Equal((120, 60), SizeOf(null, 60, null));
        Assert.Equal((100, 50), SizeOf(null, null, 2.5));
        Assert.Equal((20, 10), SizeOf(null, null, 0.5));
    }

    /// <summary>
    ///     Test that a drawing that is not asked for another size is returned as written (its root keeps its own size), and
    ///     that a drawing that is asked for one keeps its content in a viewBox of its natural size, so that nothing is
    ///     redrawn: the same drawing at two sizes has the same content.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgComposition_SizedCopyKeepsTheContentInItsViewBox()
    {
        // Arrange
        var location = ContentLocation.Parse("docs/figure.svg");
        using var natural = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(PictureFixtures.Bytes(WithoutViewBox)), location, Options(null, null, null));
        using var larger = CanvasNetViewer.RenderPicture(PictureFixtures.Stream(PictureFixtures.Bytes(WithoutViewBox)), location, Options(null, null, 3));

        // Act
        var naturalRoot = SvgDocument.Parse(natural.Svg!).Root;
        var largerRoot = SvgDocument.Parse(larger.Svg!).Root;

        // Assert
        Assert.Equal((40, 20), (natural.Width, natural.Height));
        Assert.Equal((120, 60), (larger.Width, larger.Height));
        Assert.NotNull(largerRoot.ViewBox);
        Assert.Equal(40, (int)largerRoot.ViewBox.Value.Width);
        Assert.Equal(20, (int)largerRoot.ViewBox.Value.Height);
        Assert.Equal(naturalRoot.Children.Count, largerRoot.Children.Count);
    }
}
