namespace Runwind.App.Tests.Golden;

/// <summary>An image as raw 4-byte pixels, row after row.</summary>
public sealed record Pixels(int Width, int Height, byte[] Data);

/// <summary>How a render differs from its golden.</summary>
/// <param name="SizeMismatch">The two images are not the same size, so nothing else was compared.</param>
/// <param name="DifferingPixels">Pixels with any channel off by more than the tolerance.</param>
/// <param name="MaxChannelDelta">The largest difference in any one channel, tolerated or not.</param>
/// <param name="Highlight">The expected image dimmed with every differing pixel in red, or null on a size mismatch.</param>
public sealed record ImageDiff(bool SizeMismatch, int DifferingPixels, int MaxChannelDelta, Pixels? Highlight)
{
    public bool IsMatch => !SizeMismatch && DifferingPixels == 0;

    public override string ToString() => SizeMismatch
        ? "the images are different sizes"
        : $"{DifferingPixels} pixel(s) differ, the largest channel difference is {MaxChannelDelta}";
}

/// <summary>
/// The project's own image comparer for golden images: exact, except that a channel off by no more
/// than <see cref="ChannelTolerance"/> is not a difference. That absorbs sub-visible rounding and
/// nothing a person could see. Not a perceptual metric: the research (research/avalonia-visual-check)
/// found SSIM passing a recoloured marker.
/// </summary>
public static class ImageComparer
{
    public const int ChannelTolerance = 2;

    private const int BytesPerPixel = 4;

    public static ImageDiff Compare(Pixels expected, Pixels actual, int channelTolerance = ChannelTolerance)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            return new ImageDiff(SizeMismatch: true, 0, 0, null);
        }

        var highlight = new byte[expected.Data.Length];
        var differing = 0;
        var maxDelta = 0;
        for (var pixel = 0; pixel < expected.Width * expected.Height; pixel++)
        {
            var offset = pixel * BytesPerPixel;
            var pixelDelta = 0;
            for (var channel = 0; channel < BytesPerPixel; channel++)
            {
                pixelDelta = Math.Max(pixelDelta, Math.Abs(expected.Data[offset + channel] - actual.Data[offset + channel]));
            }

            maxDelta = Math.Max(maxDelta, pixelDelta);
            if (pixelDelta > channelTolerance)
            {
                differing++;
                highlight[offset] = 0; // BGRA: opaque red
                highlight[offset + 1] = 0;
                highlight[offset + 2] = 255;
                highlight[offset + 3] = 255;
            }
            else
            {
                for (var channel = 0; channel < 3; channel++)
                {
                    highlight[offset + channel] = (byte)(expected.Data[offset + channel] / 4);
                }

                highlight[offset + 3] = 255;
            }
        }

        return new ImageDiff(SizeMismatch: false, differing, maxDelta, new Pixels(expected.Width, expected.Height, highlight));
    }
}
