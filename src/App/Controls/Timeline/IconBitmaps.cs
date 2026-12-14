using System.Runtime.CompilerServices;
using Avalonia.Media.Imaging;
using Serilog;

namespace Runwind.App.Controls.Timeline;

/// <summary>Spell icons decoded for drawing, each once, for as long as their bytes are held.</summary>
internal static class IconBitmaps
{
    private static readonly ConditionalWeakTable<byte[], Decoded> Cache = [];

    /// <summary>The picture in <paramref name="body"/>, or null when there is none yet or it can't be decoded.</summary>
    public static Bitmap? Of(byte[]? body) => body is null ? null : Cache.GetValue(body, Decode).Picture;

    private static Decoded Decode(byte[] body)
    {
        try
        {
            using var stream = new MemoryStream(body);
            return new Decoded(new Bitmap(stream));
        }
        catch (Exception ex)
        {
            // Bytes that only start like a JPEG. The mark keeps its glyph.
            Log.ForContext(typeof(IconBitmaps)).Warning(ex, "An icon of {Bytes} bytes can't be decoded", body.Length);
            return new Decoded(null);
        }
    }

    private sealed record Decoded(Bitmap? Picture);
}
