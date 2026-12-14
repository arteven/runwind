using Shouldly;

namespace Runwind.App.Tests.Golden;

public class ImageComparerTests
{
    private static Pixels Image(int width, int height, byte fill)
    {
        var data = new byte[width * height * 4];
        Array.Fill(data, fill);
        return new Pixels(width, height, data);
    }

    private static Pixels With(Pixels image, int x, int y, int channel, byte value)
    {
        var data = (byte[])image.Data.Clone();
        data[((y * image.Width) + x) * 4 + channel] = value;
        return image with { Data = data };
    }

    [Fact]
    public void Identical_images_match()
    {
        var diff = ImageComparer.Compare(Image(4, 3, 100), Image(4, 3, 100));

        diff.IsMatch.ShouldBeTrue();
        diff.DifferingPixels.ShouldBe(0);
        diff.MaxChannelDelta.ShouldBe(0);
    }

    [Fact]
    public void A_difference_within_the_tolerance_is_not_a_difference_but_is_reported()
    {
        var expected = Image(4, 3, 100);

        var diff = ImageComparer.Compare(expected, With(expected, 1, 1, 0, (byte)(100 + ImageComparer.ChannelTolerance)));

        diff.IsMatch.ShouldBeTrue();
        diff.MaxChannelDelta.ShouldBe(ImageComparer.ChannelTolerance);
    }

    [Fact]
    public void One_pixel_past_the_tolerance_is_a_mismatch()
    {
        var expected = Image(4, 3, 100);

        var diff = ImageComparer.Compare(expected, With(expected, 3, 2, 2, (byte)(100 + ImageComparer.ChannelTolerance + 1)));

        diff.IsMatch.ShouldBeFalse();
        diff.DifferingPixels.ShouldBe(1);
    }

    [Fact]
    public void A_recoloured_marker_is_a_mismatch()
    {
        // The regression an SSIM threshold let through: a few pixels changing from one colour to another.
        var expected = Image(40, 40, 30);
        var actual = expected;
        for (var x = 10; x < 14; x++)
        {
            for (var y = 10; y < 14; y++)
            {
                actual = With(actual, x, y, 2, 255);
            }
        }

        var diff = ImageComparer.Compare(expected, actual);

        diff.IsMatch.ShouldBeFalse();
        diff.DifferingPixels.ShouldBe(16);
    }

    [Fact]
    public void Images_of_different_sizes_do_not_match()
    {
        var diff = ImageComparer.Compare(Image(4, 3, 0), Image(4, 4, 0));

        diff.IsMatch.ShouldBeFalse();
        diff.SizeMismatch.ShouldBeTrue();
        diff.Highlight.ShouldBeNull();
    }

    [Fact]
    public void The_highlight_marks_only_the_differing_pixels_in_red()
    {
        var expected = Image(2, 1, 100);
        var diff = ImageComparer.Compare(expected, With(expected, 1, 0, 1, 200));

        var data = diff.Highlight!.Data;
        data[4..8].ShouldBe(new byte[] { 0, 0, 255, 255 });
        data[0..4].ShouldBe(new byte[] { 25, 25, 25, 255 });
    }
}
