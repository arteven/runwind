using Runwind.Core.GameData;
using SkiaSharp;

namespace Runwind.App.Snapshots;

/// <summary>
/// Made-up spell icons for the design states: a 56×56 JPEG for each name, its colours and shape after the name, the
/// same on every machine. The real art is downloaded at runtime and never committed.
/// </summary>
internal static class SampleIcons
{
    private const int Size = 56;

    public static byte[] Jpeg(IconName name)
    {
        // FNV-1a: string.GetHashCode differs from run to run.
        var hash = name.Value.Aggregate(2166136261u, (soFar, letter) => unchecked((soFar ^ letter) * 16777619u));
        var hue = hash % 360;

        using var bitmap = new SKBitmap(Size, Size);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColor.FromHsv(hue, 70, 40));
            using var paint = new SKPaint { Color = SKColor.FromHsv((hue + 40) % 360, 45, 95), IsAntialias = true };
            var shape = (hash / 360) % 3;
            if (shape == 0)
            {
                canvas.DrawCircle(Size / 2f, Size / 2f, 16, paint);
            }
            else if (shape == 1)
            {
                canvas.DrawRect(SKRect.Create(10, 22, 36, 12), paint);
            }
            else
            {
                using var triangle = new SKPath();
                triangle.MoveTo(28, 8);
                triangle.LineTo(48, 46);
                triangle.LineTo(8, 46);
                triangle.Close();
                canvas.DrawPath(triangle, paint);
            }
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }
}
