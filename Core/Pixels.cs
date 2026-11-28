namespace Ars.Core;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";
    public (double H, double S, double V, double SL, double L) Cylindrical()
    {
        double r = R / 255d, g = G / 255d, b = B / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var l = (max + min) / 2;
        if (delta == 0) return (0, 0, max, 0, l);
        var h = max == r ? (g - b) / delta : max == g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
        return ((h * 60 + 360) % 360, delta / max, max, delta / (1 - Math.Abs(2 * l - 1)), l);
    }

    public (double L, double A, double B) Lab()
    {
        double r = Pixels.Linear[R], g = Pixels.Linear[G], b = Pixels.Linear[B];
        double x = (.4360747 * r + .3850649 * g + .1430804 * b) / .96422;
        double y = .2225045 * r + .7168786 * g + .0606169 * b;
        double z = (.0139322 * r + .0971045 * g + .7141733 * b) / .82521;
        static double F(double t) => t > 216d / 24389 ? Math.Cbrt(t) : (24389d / 27 * t + 16) / 116;
        double fx = F(x), fy = F(y), fz = F(z);
        return (Math.Clamp(116 * fy - 16, 0, 100), 500 * (fx - fy), 200 * (fy - fz));
    }
}

public sealed record Raster(int Width, int Height, byte[] Bytes)
{
    public Rgb? Read(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return null;
        int p = (y * Width + x) * 4;
        return Bytes[p + 3] == 0 ? null : new Rgb(Bytes[p + 2], Bytes[p + 1], Bytes[p]);
    }
}

public static class Pixels
{
    public static readonly float[] Linear = Enumerable.Range(0, 256).Select(i =>
    {
        double x = i / 255d;
        return (float)(x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4));
    }).ToArray();
    static readonly byte[] Gamma = Enumerable.Range(0, 65536).Select(i =>
    {
        double x = i / 65535d;
        return (byte)Math.Round(255 * (x <= .0031308 ? 12.92 * x : 1.055 * Math.Pow(x, 1 / 2.4) - .055));
    }).ToArray();

    /// <summary>Neutral sRGB gray with the same CIE L* as the color, and L* on a 0–10 painter's value scale.</summary>
    public static (Rgb Gray, double Value) Value(Rgb color)
    {
        double l = color.Lab().L;
        double y = l > 8 ? Math.Pow((l + 16) / 116, 3) : l / (24389d / 27);
        byte v = Encode(y);
        return (new Rgb(v, v, v), l / 10);
    }

    public static byte Encode(double value) => Gamma[(int)Math.Round(65535 * Math.Clamp(value, 0, 1))];
    public static double Luma(double r, double g, double b) => .2126 * r + .7152 * g + .0722 * b;

    public static Rgb? Mean(Raster raster, int x, int y, int size, Crop crop)
    {
        int left = Math.Max(0, (int)(crop.Left * raster.Width));
        int top = Math.Max(0, (int)(crop.Top * raster.Height));
        int right = Math.Min(raster.Width, (int)Math.Ceiling((1 - crop.Right) * raster.Width));
        int bottom = Math.Min(raster.Height, (int)Math.Ceiling((1 - crop.Bottom) * raster.Height));
        double r = 0, g = 0, b = 0, weight = 0;
        for (int j = Math.Max(top, y - size / 2); j <= Math.Min(bottom - 1, y + size / 2); j++)
        for (int i = Math.Max(left, x - size / 2); i <= Math.Min(right - 1, x + size / 2); i++)
        {
            int p = (j * raster.Width + i) * 4;
            int alpha = raster.Bytes[p + 3];
            r += Linear[raster.Bytes[p + 2]] * alpha;
            g += Linear[raster.Bytes[p + 1]] * alpha;
            b += Linear[raster.Bytes[p]] * alpha;
            weight += alpha;
        }
        return weight == 0 ? null : new Rgb(Encode(r / weight), Encode(g / weight), Encode(b / weight));
    }

    public static (int[] Histogram, Rgb[] Palette) Analyze(Raster image, Crop crop)
    {
        var histogram = new int[64];
        var buckets = new Dictionary<int, (int Count, int R, int G, int B)>();
        int stride = Math.Max(1, (int)Math.Sqrt(image.Width * (double)image.Height / 55_000));
        var data = image.Bytes;
        for (int y = (int)(image.Height * crop.Top); y < image.Height * (1 - crop.Bottom); y += stride)
        for (int x = (int)(image.Width * crop.Left); x < image.Width * (1 - crop.Right); x += stride)
        {
            int i = (y * image.Width + x) * 4;
            if (data[i + 3] < 24) continue;
            int r = data[i + 2], g = data[i + 1], b = data[i];
            histogram[Encode(Luma(Linear[r], Linear[g], Linear[b])) >> 2]++;
            int key = ((r >> 5) << 6) | ((g >> 5) << 3) | (b >> 5);
            var current = buckets.GetValueOrDefault(key);
            buckets[key] = (current.Count + 1, current.R + r, current.G + g, current.B + b);
        }
        var colors = new List<Rgb>();
        foreach (var v in buckets.Values.OrderByDescending(v => v.Count))
        {
            Rgb color = new((byte)(v.R / v.Count), (byte)(v.G / v.Count), (byte)(v.B / v.Count));
            if (colors.Any(c => Math.Pow(c.R - color.R, 2) + Math.Pow(c.G - color.G, 2) + Math.Pow(c.B - color.B, 2) < 32 * 32)) continue;
            colors.Add(color);
            if (colors.Count == 8) break;
        }
        return (histogram, colors.ToArray());
    }
}
