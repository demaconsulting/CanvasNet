using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the link finder and the rebasing of the SvgFlattener unit: which <c>image</c> elements of the typed
///     model link a file, and how a relative link is rewritten for another folder.
/// </summary>
public class SvgFlattenerLinkTests
{
    /// <summary>
    ///     Finds the links of a drawing read into the typed model.
    /// </summary>
    /// <param name="text">The text of the drawing.</param>
    /// <returns>The links.</returns>
    private static List<SvgFlattener.ImageLink> Find(string text)
    {
        return SvgFlattener.FindImageLinks(SvgReader.Read(text));
    }

    /// <summary>
    ///     Test that tabs, line breaks, and spaces around the equals sign do not matter, and that the line of the element is
    ///     the one its start tag begins on.
    /// </summary>
    [Fact]
    public void SvgFlattener_FindImageLinks_TabsNewlinesAndSpacesAroundEquals_FindsLinkAndLine()
    {
        // Arrange
        const string text = "<svg xmlns='http://www.w3.org/2000/svg'>\n\t<image\twidth='1'\n  href \t=\n \"a.mmd\"/></svg>";

        // Act
        var link = Assert.Single(Find(text));

        // Assert
        Assert.Equal(("a.mmd", 2), (link.Href, link.Line));
    }

    /// <summary>
    ///     Test that characters outside the basic plane before the attribute do not matter.
    /// </summary>
    [Fact]
    public void SvgFlattener_FindImageLinks_SurrogatePairsBeforeAttribute_FindsLink()
    {
        // Arrange: a character that is two UTF-16 units and four UTF-8 bytes
        const string text = "<svg xmlns='http://www.w3.org/2000/svg'><image title='\U0001F600\U0001F600' href='b.scad'/></svg>";

        // Act
        var link = Assert.Single(Find(text));

        // Assert
        Assert.Equal("b.scad", link.Href);
    }

    /// <summary>
    ///     Test that lone carriage returns count as line breaks.
    /// </summary>
    [Fact]
    public void SvgFlattener_FindImageLinks_CrOnlyLineBreaks_CountsLines()
    {
        // Arrange
        const string text = "<svg xmlns='http://www.w3.org/2000/svg'>\r\r<image\rhref='c.pdf'/>\r\n<image href='d.pdf'/></svg>";

        // Act
        var links = Find(text);

        // Assert
        Assert.Equal(["c.pdf", "d.pdf"], links.Select(link => link.Href));
        Assert.Equal([3, 5], links.Select(link => link.Line));
    }

    /// <summary>
    ///     Test that the link is the decoded, trimmed value as the renderer asks the resolver for it, and that <c>href</c>
    ///     wins over <c>xlink:href</c>.
    /// </summary>
    [Fact]
    public void SvgFlattener_FindImageLinks_EntitiesAndWhiteSpace_LinkIsDecodedAndTrimmed()
    {
        // Arrange
        const string text = "<svg xmlns='http://www.w3.org/2000/svg' xmlns:x='http://www.w3.org/1999/xlink'>"
                            + "<image href=' c.vl.json#param.a=1&amp;param.b=2 ' x:href='other.mmd'/><image x:href='d.mmd'/></svg>";

        // Act
        var links = Find(text);

        // Assert
        Assert.Equal(["c.vl.json#param.a=1&param.b=2", "d.mmd"], links.Select(link => link.Href));
    }

    /// <summary>
    ///     Test that markup in comments and character data is not found, and that an image the model does not keep (inside
    ///     a <c>foreignObject</c>) has no link.
    /// </summary>
    [Fact]
    public void SvgFlattener_FindImageLinks_ImageInCommentCdataOrForeignObject_Ignored()
    {
        // Arrange
        const string text = "<svg xmlns='http://www.w3.org/2000/svg'><!-- <image href='a.mmd'/> --><style><![CDATA[<image href='b.mmd'/>]]></style>"
                            + "<foreignObject><image href='c.mmd'/></foreignObject><image width='1'/></svg>";

        // Act / Assert
        Assert.Empty(Find(text));
    }

    /// <summary>
    ///     Test that images are found in every container, in document order: a definition, a symbol, a pattern, a marker,
    ///     a nested <c>svg</c>, and a link of a prefixed element.
    /// </summary>
    [Fact]
    public void SvgFlattener_FindImageLinks_ImagesInEveryContainer_FoundInDocumentOrder()
    {
        // Arrange
        const string text = "<s:svg xmlns:s='http://www.w3.org/2000/svg' xmlns:x='http://www.w3.org/1999/xlink'>"
                            + "<s:defs><s:image x:href='1.pptx'/></s:defs><s:symbol><s:image x:href='2.pptx'/></s:symbol>"
                            + "<s:pattern width='1' height='1'><s:image x:href='3.pptx'/></s:pattern><s:marker><s:image x:href='4.pptx'/></s:marker>"
                            + "<s:svg><s:image x:href='5.pptx'/></s:svg><s:g><s:image x:href='6.pptx'/></s:g></s:svg>";

        // Act
        var links = Find(text);

        // Assert
        Assert.Equal(["1.pptx", "2.pptx", "3.pptx", "4.pptx", "5.pptx", "6.pptx"], links.Select(link => link.Href));
    }

    /// <summary>
    ///     Test that a link is rebased to a sibling folder and a parent folder.
    /// </summary>
    [Fact]
    public void SvgFlattener_RebaseLink_SiblingAndParent_RelativePaths()
    {
        // Arrange
        var root = Path.GetFullPath(Path.Join(Path.GetTempPath(), "flatten-rebase"));
        var input = Path.Join(root, "docs");
        var output = Path.Join(root, "out", "deep");

        // Act / Assert
        Assert.Equal("../../docs/logo.png", SvgFlattener.RebaseLink("logo.png", input, output));
        Assert.Equal("../../shared/a.png", SvgFlattener.RebaseLink("../shared/a.png", input, output));
        Assert.Equal("docs/img/a.png", SvgFlattener.RebaseLink("img/a.png", input, root));
    }

    /// <summary>
    ///     Test that the query and the fragment are kept as written (the writer escapes them), and the path is
    ///     percent-encoded.
    /// </summary>
    [Fact]
    public void SvgFlattener_RebaseLink_FragmentAndSpecialCharacters_KeptAndEncoded()
    {
        // Arrange
        var root = Path.GetFullPath(Path.Join(Path.GetTempPath(), "flatten-rebase"));
        var output = Path.Join(root, "out");

        // Act / Assert
        Assert.Equal("../my%20chart.vl.json#param.a=1&param.b='x'", SvgFlattener.RebaseLink("my chart.vl.json#param.a=1&param.b='x'", root, output));
        Assert.Equal("../a%20b.pdf?v=1#page=2", SvgFlattener.RebaseLink("a%20b.pdf?v=1#page=2", root, output));
    }

    /// <summary>
    ///     Test that a link that is not a relative path is left alone.
    /// </summary>
    [Fact]
    public void SvgFlattener_RebaseLink_NotRelativePath_Untouched()
    {
        // Arrange
        var root = Path.GetFullPath(Path.Join(Path.GetTempPath(), "flatten-rebase"));
        var output = Path.Join(root, "out");

        // Act / Assert
        Assert.Null(SvgFlattener.RebaseLink("data:image/png;base64,AAAA", root, output));
        Assert.Null(SvgFlattener.RebaseLink("https://example.com/a.png", root, output));
        Assert.Null(SvgFlattener.RebaseLink("#mark", root, output));
        Assert.Null(SvgFlattener.RebaseLink("/abs/a.png", root, output));
        Assert.Null(SvgFlattener.RebaseLink(string.Empty, root, output));
    }

    /// <summary>
    ///     Test that a link whose path contains a null character is left alone instead of failing the rebase.
    /// </summary>
    [Fact]
    public void SvgFlattener_RebaseLink_InvalidPath_Untouched()
    {
        // Arrange
        var root = Path.GetFullPath(Path.Join(Path.GetTempPath(), "flatten-rebase"));
        var output = Path.Join(root, "out");

        // Act / Assert: an encoded null character in the file name, and in a folder name with a fragment
        Assert.Null(SvgFlattener.RebaseLink("x%00.png", root, output));
        Assert.Null(SvgFlattener.RebaseLink("a%00b/c.pdf#page=2", root, output));
    }

    /// <summary>
    ///     Test that a link too long for the file system does not fail the rebase.
    /// </summary>
    [Fact]
    public void SvgFlattener_RebaseLink_VeryLongPath_DoesNotThrow()
    {
        // Arrange: a path longer than Windows allows (other systems rebase it)
        var root = Path.GetFullPath(Path.Join(Path.GetTempPath(), "flatten-rebase"));
        var output = Path.Join(root, "out");
        var link = new string('a', 40000) + ".png";

        // Act
        var exception = Record.Exception(() => SvgFlattener.RebaseLink(link, root, output));

        // Assert
        Assert.Null(exception);
    }

    /// <summary>
    ///     Test the regression that a Windows drive or UNC path is classified as rooted on every platform (the check does
    ///     not depend on the platform's own path rules), and that relative paths, rooted POSIX paths, and schemes are not.
    /// </summary>
    /// <param name="path">The decoded path.</param>
    /// <param name="expected">Whether it is a Windows drive or UNC path.</param>
    [Theory]
    [InlineData(@"C:\x.png", true)]
    [InlineData("C:/x.png", true)]
    [InlineData("c:x.png", true)]
    [InlineData("Z:", true)]
    [InlineData(@"\\server\share\x.png", true)]
    [InlineData(@"\x.png", true)]
    [InlineData("x.png", false)]
    [InlineData("img/x.png", false)]
    [InlineData("../x.png", false)]
    [InlineData("/abs/x.png", false)]
    [InlineData("//server/share/x.png", false)]
    [InlineData("1:x.png", false)]
    [InlineData("C", false)]
    [InlineData("", false)]
    public void SvgFlattener_IsWindowsRootedPath_DriveAndUncPaths_ClassifiedOnEveryPlatform(string path, bool expected)
    {
        // Act
        var rooted = SvgFlattener.IsWindowsRootedPath(path);

        // Assert
        Assert.Equal(expected, rooted);
    }

    /// <summary>
    ///     Test the regression that a Windows drive or UNC link, written plainly or percent-encoded, is left as written when
    ///     the copy goes to another folder, on every platform (on Linux and macOS the platform's own rules would read it as
    ///     a relative file name and rebase it).
    /// </summary>
    /// <param name="href">The link.</param>
    [Theory]
    [InlineData(@"C:\x.png")]
    [InlineData("C:/x.png")]
    [InlineData("C:/x.pdf#page=2")]
    [InlineData(@"\\server\share\x.png")]
    [InlineData("%5C%5Cserver%5Cshare%5Cx.png")]
    [InlineData(@"\x.png")]
    public void SvgFlattener_RebaseLink_WindowsDriveOrUncLink_UntouchedOnEveryPlatform(string href)
    {
        // Arrange
        var root = Path.GetFullPath(Path.Join(Path.GetTempPath(), "flatten-rebase"));
        var output = Path.Join(root, "out");

        // Act
        var moved = SvgFlattener.RebaseLink(href, root, output);

        // Assert
        Assert.Null(moved);
    }
}
