using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ars.Core;
using SkiaSharp;

namespace Ars;

sealed record Decoded(BitmapSource? Bitmap, Raster Raster, string ColorInfo, int Width, int Height);

static class ImageFiles
{
    public const int PreviewSize = 1800;
    const long MaxPixels = 64_000_000;

    public static Decoded Load(string path, int limit, bool makeBitmap = true)
    {
        if (Path.GetExtension(path).Equals(".webp", StringComparison.OrdinalIgnoreCase))
            return LoadWebP(path, limit, makeBitmap);
        using var stream = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand);
        var frame = decoder.Frames[0];
        int width = frame.PixelWidth, height = frame.PixelHeight;
        CheckSize(width, height);
        int orientation = Orientation(frame);
        BitmapSource source = frame;
        string colorInfo = "sRGB presunto";
        if (frame.ColorContexts is { Count: > 0 } contexts)
        {
            try
            {
                source = new ColorConvertedBitmap(frame, contexts[0], new ColorContext(PixelFormats.Bgra32), PixelFormats.Bgra32);
                colorInfo = "ICC → sRGB";
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or FileFormatException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                colorInfo = "Unreadable ICC profile · assuming sRGB";
            }
        }
        if (limit > 0 && Math.Max(width, height) > limit)
        {
            double scale = limit / (double)Math.Max(width, height);
            source = new TransformedBitmap(source, new ScaleTransform(Math.Max(1d / width, scale), Math.Max(1d / height, scale)));
        }
        if (source.Format != PixelFormats.Bgra32) source = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var data = new byte[checked(source.PixelWidth * source.PixelHeight * 4)];
        source.CopyPixels(data, source.PixelWidth * 4, 0);
        var raster = Reorient(new Raster(source.PixelWidth, source.PixelHeight, data), orientation);
        if (orientation >= 5) (width, height) = (height, width);
        return new Decoded(makeBitmap ? Bitmap(raster) : null, raster, colorInfo, width, height);
    }

    static Decoded LoadWebP(string path, int limit, bool makeBitmap)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException("Unreadable WebP file.");
        int width = codec.Info.Width, height = codec.Info.Height;
        CheckSize(width, height);
        using var srgb = SKColorSpace.CreateSrgb();
        using var full = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul, srgb));
        var result = codec.GetPixels(full.Info, full.GetPixels());
        if (result != SKCodecResult.Success) throw new InvalidDataException("Incomplete WebP decoding.");
        double scale = limit > 0 ? Math.Min(1, limit / (double)Math.Max(width, height)) : 1;
        using var scaled = scale < 1 ? full.Resize(new SKImageInfo(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)),
            SKColorType.Bgra8888, SKAlphaType.Unpremul, srgb), new SKSamplingOptions(SKFilterMode.Linear)) : null;
        var decoded = scaled ?? full;
        var data = new byte[checked(decoded.Width * decoded.Height * 4)];
        System.Runtime.InteropServices.Marshal.Copy(decoded.GetPixels(), data, 0, data.Length);
        int orientation = (int)codec.EncodedOrigin;
        var raster = Reorient(new Raster(decoded.Width, decoded.Height, data), orientation);
        if (orientation >= 5) (width, height) = (height, width);
        return new Decoded(makeBitmap ? Bitmap(raster) : null, raster, "WebP · sRGB", width, height);
    }

    public static BitmapSource Bitmap(Raster image)
    {
        var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgra32,
            null, image.Bytes, image.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    static void CheckSize(int w, int h)
    {
        if (w <= 0 || h <= 0 || (long)w * h > MaxPixels || Math.Max(w, h) > 30000)
            throw new InvalidDataException("The image exceeds the 64 megapixel limit.");
    }

    static int Orientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata info)
                foreach (string key in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" })
                {
                    if (info.ContainsQuery(key) && info.GetQuery(key) is ushort n and >= 1 and <= 8) return n;
                }
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException) { }
        return 1;
    }

    static Raster Reorient(Raster original, int code)
    {
        if (code is < 2 or > 8) return original;
        var pixels = new byte[original.Bytes.Length];
        int w = original.Width, h = original.Height;
        int outputWidth = code >= 5 ? h : w;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            (int dx, int dy) = code switch
            {
                2 => (w - 1 - x, y), 3 => (w - 1 - x, h - 1 - y),
                4 => (x, h - 1 - y), 5 => (y, x), 6 => (h - 1 - y, x),
                7 => (h - 1 - y, w - 1 - x), _ => (y, w - 1 - x)
            };
            Buffer.BlockCopy(original.Bytes, (y * w + x) * 4, pixels, (dy * outputWidth + dx) * 4, 4);
        }
        return new Raster(outputWidth, code >= 5 ? w : h, pixels);
    }
}
