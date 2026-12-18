using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Round-trip tests of symbol dictionaries, text regions and generic refinement regions: streams built by the test-only
///     encoder (<see cref="Jbig2TextTestEncoder"/>) in every supported mode decode to the page the encoder's independent
///     renderer computed.
/// </summary>
public class Jbig2TextRegionTests
{
    /// <summary>The names of the vectors.</summary>
    public static IEnumerable<object[]> VectorNames() => Jbig2TextVectors.All().Select(v => new object[] { v.Name });

    /// <summary>Tests that each vector decodes to the page its renderer computed.</summary>
    [Theory]
    [MemberData(nameof(VectorNames))]
    public void Jbig2Codec_Decode_EncodedVector_ReproducesTheRenderedPage(string name)
    {
        // Arrange
        var vector = Jbig2TextVectors.All().Single(v => v.Name == name);

        // Act
        var image = Jbig2Codec.Decode(vector.Stream, vector.Globals);

        // Assert
        Assert.Equal((vector.Expected.W, vector.Expected.H), (image.Width, image.Height));
        Assert.Equal(vector.Expected.P, Jbig2CodecTests.Pixels(image));
    }
}
