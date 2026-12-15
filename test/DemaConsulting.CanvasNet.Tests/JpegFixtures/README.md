# JPEG Test Fixtures

These JPEG files were generated with [ImageMagick](https://imagemagick.org/) 7.1.2 from
`basn2c08.png` in the `PngSuite` conformance corpus, exercising the entropy coding and chroma
subsampling combinations `JpegCodec` supports:

| File | SOF Marker | Chroma Subsampling | Notes |
| ------ | ----------- | --------------------- | ------- |
| `baseline_420.jpg` | SOF0 (baseline) | 4:2:0 | Most common combination in the wild |
| `baseline_422.jpg` | SOF0 (baseline) | 4:2:2 | |
| `baseline_444.jpg` | SOF0 (baseline) | 4:4:4 (no subsampling) | |
| `progressive_420.jpg` | SOF2 (progressive) | 4:2:0 | Common for web-optimized images |
| `grayscale_baseline.jpg` | SOF0 (baseline) | N/A (single component) | |
| `cmyk_baseline.jpg` | SOF0 (baseline) | 4:4:4, four components | Adobe `APP14` (transform 0), inverted CMYK; 16x16, quadrants of cyan, magenta, yellow and black ink |
| `cmyk_progressive.jpg` | SOF2 (progressive) | 4:4:4, four components | The same image, progressive |

Generated with, for example:

```pwsh
magick basn2c08.png -sampling-factor 4:2:0 -interlace none -quality 90 baseline_420.jpg
magick basn2c08.png -sampling-factor 4:2:0 -interlace plane -quality 90 progressive_420.jpg
magick basn2c08.png -colorspace Gray -interlace none -quality 90 grayscale_baseline.jpg
```

Verified directly against each file's raw bytes (not assumed from ImageMagick's options): the SOF
marker (`0xFFC0` for baseline, `0xFFC2` for progressive) and `identify -format
"%[jpeg:sampling-factor]"` output were checked before committing these fixtures.

Since JPEG is a lossy format, tests compare decoded pixels against the known source pixel data
using a similarity tolerance, not exact equality.

## CMYK fixtures

`cmyk_baseline.jpg` and `cmyk_progressive.jpg` were written once with [Pillow](https://python-pillow.org/)
12.1.1 (libjpeg-turbo), a 16x16 `CMYK` image whose four 8x8 quadrants hold full-strength cyan (top left),
magenta (top right), yellow (bottom left) and black (bottom right) ink, with no other source image:

```python
from PIL import Image
im = Image.new("CMYK", (16, 16))
quadrants = {(0, 0): (255, 0, 0, 0), (1, 0): (0, 255, 0, 0), (0, 1): (0, 0, 255, 0), (1, 1): (0, 0, 0, 255)}
for (qx, qy), ink in quadrants.items():
    for y in range(8):
        for x in range(8):
            im.putpixel((qx * 8 + x, qy * 8 + y), ink)
im.save("cmyk_baseline.jpg", quality=95, subsampling=0)
im.save("cmyk_progressive.jpg", quality=95, subsampling=0, progressive=True)
```

Both files carry an Adobe `APP14` segment (transform 0) and store the ink inverted, as Photoshop does. The
YCCK, RGB-component and malformed-`APP14` cases need no fixtures: the tests write them with the test-only encoder
`TestSupport\JpegTestEncoder.cs`.
