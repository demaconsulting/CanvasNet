using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the SvgReadBudget class: the size budgets of the SVG reader that the writers of the library keep, counted
///     as the reader counts them.
/// </summary>
public class SvgReadBudgetTests
{
    /// <summary>The header of the data URIs of the tests.</summary>
    private const string Header = "data:image/png;base64,";

    /// <summary>
    ///     Reads a document from its body.
    /// </summary>
    /// <param name="body">The markup inside the root element.</param>
    /// <returns>The model.</returns>
    private static SvgDocument Read(string body) =>
        SvgReader.Read($"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink'>{body}</svg>");

    /// <summary>
    ///     Test that the characters of embedded image data are the values of the data URIs of <c>image</c> and <c>feImage</c>
    ///     elements, as they are written (an <c>image</c> as read, an <c>feImage</c> trimmed), at any depth, and no other link.
    /// </summary>
    [Fact]
    public void SvgReadBudget_ImageDataCharacters_CountsTheDataUrisOfImagesAndFilterImages()
    {
        // Arrange: a picture in a group, one with white space around its value, a filter image, a file link, and a fragment link
        var first = Header + new string('A', 100);
        var spaced = $" {Header}{new string('B', 50)} ";
        var filterImage = Header + new string('C', 30);
        var document = Read(
            $"<g><image href='{first}'/></g><image href='{spaced}'/><filter id='f'><feImage href='{filterImage}'/></filter>"
            + "<image href='photo.png'/><image href='#other'/>");

        // Act
        var characters = SvgReadBudget.ImageDataCharacters(document);
        var size = SvgPictureSplicer.Measure(document);

        // Assert: the image as written keeps its white space, the filter image does not
        Assert.Equal(first.Length + spaced.Length + filterImage.Length, characters);
        Assert.Equal(characters, size.DataCharacters);
    }

    /// <summary>
    ///     Test that the reader's budgets are met as the reader meets them: the characters that are not image data against the
    ///     document budget and the image data against the image budget, each at its limit and one past it.
    /// </summary>
    [Fact]
    public void SvgReadBudget_Violation_AcceptsEachLimitAndNamesWhatIsOver()
    {
        // Arrange / Act
        var atBoth = SvgReadBudget.Violation(SvgLimits.MaxDocumentCharacters + SvgLimits.MaxImageDataCharacters, SvgLimits.MaxImageDataCharacters);
        var pictureOnly = SvgReadBudget.Violation(SvgLimits.MaxImageDataCharacters + 100, SvgLimits.MaxImageDataCharacters);
        var overData = SvgReadBudget.Violation(SvgLimits.MaxImageDataCharacters + 1, SvgLimits.MaxImageDataCharacters + 1);
        var overText = SvgReadBudget.Violation(SvgLimits.MaxDocumentCharacters + 1, 0);
        var overTextBesideData = SvgReadBudget.Violation(SvgLimits.MaxDocumentCharacters + 1 + 7_000_000, 7_000_000);

        // Assert
        Assert.Null(atBoth);
        Assert.Null(pictureOnly);
        Assert.Contains("67108864 characters of embedded image data", overData, StringComparison.Ordinal);
        Assert.Contains("5000000 characters that are not embedded image data", overText, StringComparison.Ordinal);
        Assert.Equal(overText, overTextBesideData);
    }
}
