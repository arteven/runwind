using Runwind.Core.Recording;
using Runwind.Core.Tools;
using Shouldly;

namespace Runwind.Core.Tests;

// Reading `gpu-screen-recorder --info`: only the plain h264, hevc and av1, and the portal.
public class GpuScreenRecorderInfoTests
{
    [Fact]
    public void Only_the_plain_codecs_count_and_their_variants_are_ignored()
    {
        var info = GpuScreenRecorderInfo.Parse("section=video_codecs\nh264_vulkan\nh264_software\nhevc_10bit\nhevc_hdr\nav1_hdr\nvp9\n");

        info.Codecs.ShouldBe(RecorderCodecs.None);
    }

    [Fact]
    public void Each_plain_codec_is_read_from_the_codecs_section()
    {
        GpuScreenRecorderInfo.Parse("section=video_codecs\nh264\nhevc_hdr\r\nav1\r\n").Codecs.ShouldBe(RecorderCodecs.H264 | RecorderCodecs.Av1);
    }

    [Fact]
    public void A_name_in_another_section_is_not_a_codec_or_a_capture_option()
    {
        var info = GpuScreenRecorderInfo.Parse("section=image_formats\nh264\nportal\nsection=capture_options\nwindow\nscreen\n");

        info.ShouldBe(new GpuScreenRecorderInfo(RecorderCodecs.None, RecorderCaptureOptions.None));
    }

    [Fact]
    public void Portal_is_read_from_the_capture_options_and_a_screen_with_a_size_is_skipped()
    {
        GpuScreenRecorderInfo.Parse("section=capture_options\nwindow\nportal\nDP-1|2560x1440\n").CaptureOptions.ShouldBe(RecorderCaptureOptions.Portal);
    }

    [Fact]
    public void Nothing_readable_is_nothing_offered()
    {
        GpuScreenRecorderInfo.Parse("gibberish").ShouldBe(new GpuScreenRecorderInfo(RecorderCodecs.None, RecorderCaptureOptions.None));
    }

    [Fact]
    public void The_codecs_offered_are_the_plain_ones_the_GPU_encodes_in_the_order_of_the_list_with_the_variants_left_out()
    {
        var info = GpuScreenRecorderInfo.Parse("section=video_codecs\nh264\nh264_vulkan\nhevc\nhevc_hdr\nhevc_10bit\nav1_hdr\nvp9\n");

        info.EncodedCodecs.ShouldBe([VideoCodec.H264, VideoCodec.Hevc]);
        info.Encodes(VideoCodec.Av1).ShouldBeFalse("only its hdr variant is listed");
        info.Encodes(VideoCodec.Hevc).ShouldBeTrue();
    }

    [Fact]
    public void A_GPU_that_encodes_nothing_plain_offers_no_codec()
    {
        GpuScreenRecorderInfo.Parse("section=video_codecs\nh264_software\n").EncodedCodecs.ShouldBeEmpty();
    }
}
