namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the public <see cref="PdfRenderLimitException"/>: the standard constructors and the stable code. That
///     <c>PdfDocument.Render</c> reports a spent limit with this type as the inner exception is asserted by the render
///     tests of the image work limit.
/// </summary>
public class PdfRenderLimitExceptionTests
{
    /// <summary>
    ///     Test that the three standard constructors keep their message and inner exception, that the default message
    ///     names a resource limit, and that every instance carries the stable code.
    /// </summary>
    [Fact]
    public void PdfRenderLimitException_Constructors_KeepMessageInnerExceptionAndCode()
    {
        // Arrange
        var inner = new InvalidDataException("limit.decoded-size");

        // Act
        var parameterless = new PdfRenderLimitException();
        var message = new PdfRenderLimitException("the image work is spent");
        var withInner = new PdfRenderLimitException("the nesting is too deep", inner);

        // Assert: messages, causes, and the code; the type is an InvalidOperationException like its siblings
        Assert.Contains("resource limit", parameterless.Message, StringComparison.Ordinal);
        Assert.Equal("the image work is spent", message.Message);
        Assert.Null(message.InnerException);
        Assert.Equal("the nesting is too deep", withInner.Message);
        Assert.Same(inner, withInner.InnerException);
        Assert.IsAssignableFrom<InvalidOperationException>(withInner);
        Assert.All([parameterless, message, withInner], e => Assert.Equal("pdf-render-limit-exceeded", e.Code));
        Assert.Equal(PdfRenderLimitException.LimitCode, parameterless.Code);
    }
}
