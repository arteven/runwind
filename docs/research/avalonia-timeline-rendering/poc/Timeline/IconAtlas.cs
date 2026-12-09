using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace TimelinePoc;

/// <summary>
/// Stand-in for game icons: 64 procedural 32×32 icons packed into one bitmap, drawn with a source rect.
/// The real app would pack the downloaded Blizzard icons the same way (one texture, many DrawImage calls).
/// </summary>
public sealed class IconAtlas
{
    public const int Size = 32, PerRow = 8, Count = 64;
    public Bitmap Bitmap { get; }

    public IconAtlas()
    {
        var wb = new WriteableBitmap(new PixelSize(Size * PerRow, Size * (Count / PerRow)), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var fb = wb.Lock())
        {
            unsafe
            {
                var p = (uint*)fb.Address;
                var stride = fb.RowBytes / 4;
                for (var i = 0; i < Count; i++)
                {
                    var (ox, oy) = (i % PerRow * Size, i / PerRow * Size);
                    var hue = i * 360.0 / Count;
                    for (var y = 0; y < Size; y++)
                    for (var x = 0; x < Size; x++)
                    {
                        var l = 0.25 + 0.35 * (x + y) / (2.0 * Size) + (((x + y + i) / 6) % 2 == 0 ? 0.12 : 0);
                        p[(oy + y) * stride + ox + x] = Hsl(hue, 0.55, l);
                    }
                }
            }
        }
        Bitmap = wb;
    }

    public Rect Source(int icon) => new(icon % Count % PerRow * Size, icon % Count / PerRow * Size, Size, Size);

    static uint Hsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, hp = h / 60, x = c * (1 - Math.Abs(hp % 2 - 1)), m = l - c / 2;
        var (r, g, b) = hp switch { < 1 => (c, x, 0d), < 2 => (x, c, 0d), < 3 => (0d, c, x), < 4 => (0d, x, c), < 5 => (x, 0d, c), _ => (c, 0d, x) };
        return 0xFF000000u | (uint)((r + m) * 255) << 16 | (uint)((g + m) * 255) << 8 | (uint)((b + m) * 255);
    }
}
