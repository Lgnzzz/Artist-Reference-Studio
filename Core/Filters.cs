namespace Ars.Core;

public static class Filters
{
    public static Raster Apply(Raster image, Study study, CancellationToken cancel = default, double scale = 1)
    {
        study = study.PixelKey();
        if (study == new Study()) return image;
        var source = image.Bytes;
        var output = (byte[])source.Clone();
        int width = image.Width, height = image.Height;
        double adjust = Math.Pow(2, study.Exposure);
        double contrast = Math.Pow(2, study.Contrast);
        double sat = 1 + study.Saturation;
        double blur = Math.Max(study.Blur * .65, study.Squint ? 15 : 0);
        int radius = Math.Clamp((int)Math.Round(Math.Min(width, height) * (study.Detail * .009 + blur * .0017)), 1,
            Math.Max(1, (int)Math.Round(96 * Math.Max(1, scale))));
        bool spatial = study.Detail > 0 || blur > 0;
        // The sliding vertical window stores per-column premultiplied linear light.
        double[] columns = spatial ? new double[width * 4] : [];
        if (spatial)
            for (int j = 0; j <= Math.Min(radius, height - 1); j++) AddRow(columns, source, width, j, 1);
        for (int y = 0; y < height; y++)
        {
            cancel.ThrowIfCancellationRequested();
            double sr = 0, sg = 0, sb = 0, sa = 0;
            if (spatial)
            {
                if (y > radius) AddRow(columns, source, width, y - radius - 1, -1);
                if (y > 0 && y + radius < height) AddRow(columns, source, width, y + radius, 1);
                for (int j = 0; j <= Math.Min(radius, width - 1); j++)
                {
                    int k = j * 4;
                    sb += columns[k]; sg += columns[k + 1]; sr += columns[k + 2]; sa += columns[k + 3];
                }
            }
            for (int x = 0; x < width; x++)
            {
                int p = (y * width + x) * 4;
                if (spatial)
                {
                    if (x > radius)
                    {
                        int k = (x - radius - 1) * 4;
                        sb -= columns[k]; sg -= columns[k + 1]; sr -= columns[k + 2]; sa -= columns[k + 3];
                    }
                    if (x > 0 && x + radius < width)
                    {
                        int k = (x + radius) * 4;
                        sb += columns[k]; sg += columns[k + 1]; sr += columns[k + 2]; sa += columns[k + 3];
                    }
                }
                if (source[p + 3] == 0) continue;
                double r = Pixels.Linear[source[p + 2]], g = Pixels.Linear[source[p + 1]], b = Pixels.Linear[source[p]];
                double y0 = Pixels.Luma(r, g, b);
                if (spatial && sa > 0)
                {
                    double meanY = Pixels.Luma(sr, sg, sb) / sa;
                    double lightEdge = Math.Abs(Math.Sqrt(y0) - Math.Sqrt(Math.Clamp(meanY, 0, 1)));
                    double chromaEdge = Math.Max(Math.Abs((r - y0) - (sr / sa - meanY)), Math.Abs((b - y0) - (sb / sa - meanY)));
                    double edge = Math.Max(lightEdge, .65 * chromaEdge);
                    double smoothing = study.Detail * .9 / (1 + 390 * edge * edge);
                    double mix = 1 - (1 - smoothing) * (1 - Math.Min(1, blur / 16));
                    r += (sr / sa - r) * mix; g += (sg / sa - g) * mix; b += (sb / sa - b) * mix;
                }
                double luma = Math.Clamp(Pixels.Luma(r, g, b), 0, 1);
                double cr = r - luma, cg = g - luma, cb = b - luma;
                if (study.Chroma > 0)
                {
                    double bins = 45 - study.Chroma * 38;
                    cr += (Math.Round(cr * bins) / bins - cr) * study.Chroma;
                    cb += (Math.Round(cb * bins) / bins - cb) * study.Chroma;
                    cg = -(.2126 * cr + .0722 * cb) / .7152;
                }
                if (study.Tonal > 0 || study.Posterize >= 2)
                {
                    double perceptual = Pixels.Encode(luma) / 255d;
                    if (study.Tonal > 0)
                    {
                        double center = perceptual < .29 ? .20 : perceptual < .65 ? .46 : .78;
                        if (perceptual < .29) center = Math.Min(center, perceptual);
                        perceptual += (center - perceptual) * study.Tonal * .78;
                    }
                    if (study.Posterize >= 2)
                    {
                        int levels = study.Posterize - 1;
                        perceptual = Math.Round(perceptual * levels) / levels;
                    }
                    luma = Pixels.Linear[(int)Math.Round(perceptual * 255)];
                }
                if (study.Contrast != 0) luma = .18 + (luma - .18) * contrast;
                luma = Math.Clamp(luma * adjust, 0, 1);
                double tint = study.Temperature * .35 * Math.Min(luma, 1 - luma);
                cr = study.Gray ? 0 : cr * sat * adjust + tint;
                cg = study.Gray ? 0 : cg * sat * adjust - tint * (.2126 - .0722) / .7152;
                cb = study.Gray ? 0 : cb * sat * adjust - tint;
                double gamut = Math.Min(MixLimit(luma, cr), Math.Min(MixLimit(luma, cg), MixLimit(luma, cb)));
                output[p + 2] = Pixels.Encode(luma + cr * gamut);
                output[p + 1] = Pixels.Encode(luma + cg * gamut);
                output[p] = Pixels.Encode(luma + cb * gamut);
            }
        }
        return new Raster(width, height, output);
    }

    static double MixLimit(double luma, double chroma) => chroma > 0
        ? Math.Min(1, (1 - luma) / chroma)
        : chroma < 0 ? Math.Min(1, luma / -chroma) : 1;

    static void AddRow(double[] columns, byte[] data, int width, int y, int direction)
    {
        int from = y * width * 4;
        for (int i = 0; i < columns.Length; i += 4)
        {
            int a = data[from + i + 3] * direction;
            columns[i] += Pixels.Linear[data[from + i]] * a;
            columns[i + 1] += Pixels.Linear[data[from + i + 1]] * a;
            columns[i + 2] += Pixels.Linear[data[from + i + 2]] * a;
            columns[i + 3] += a;
        }
    }
}
