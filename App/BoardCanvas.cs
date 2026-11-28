using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ars.Core;

namespace Ars;

sealed partial class BoardCanvas : FrameworkElement
{
    static readonly Brush Edge = StudioTheme.Brush("AccentBrush"), Handle = StudioTheme.Brush("AccentTextBrush");
    static readonly Brush Placeholder = Fill("#292929"), Fail = Fill("#363636");
    static readonly Brush GridLight = Fill("#FFFFFF"), GridDark = Fill("#000000");
    static readonly Brush BadgeInk = StudioTheme.Brush("AccentInkBrush"), Label = Fill("#D9111820");
    static readonly Pen Perimeter = new(Edge, 1.2), BadgeRing = new(Fill("#111820"), 1.5), LockStroke = new(Fill("#111820"), 1.4);
    static readonly Geometry LockShape = Geometry.Parse("M -3.2,-1 V -3.6 A 3.2,3.2 0 0 1 3.2,-3.6 V -1");
    static readonly Typeface LabelFace = new("Segoe UI Variable Text, Segoe UI");
    sealed record Cached(string Asset, Decoded Source, int Tier, long Age);
    sealed record Rendered(Study Key, Raster Input, BitmapSource Bitmap, Raster Raster, long Age);
    readonly Dictionary<string, Cached> decoded = [];
    readonly Dictionary<Guid, Rendered> rendered = [];
    readonly Dictionary<string, Task<Decoded>> loading = [];
    readonly Dictionary<string, string> errors = [];
    readonly Dictionary<Guid, Study> filterErrors = [];
    readonly Dictionary<Guid, (Study Key, Raster Input, CancellationTokenSource Cancel)> filtering = [];
    readonly SemaphoreSlim decoders = new(2);
    readonly SemaphoreSlim processors = new(2);
    long clock;
    int lastAccessGeneration;
    Board board = new();
    public Board Board
    {
        get => board;
        set
        {
            board = value;
            Selection.RemoveWhere(id => value.References.All(r => r.Id != id));
            InvalidateVisual();
        }
    }

    public Storage? Storage { get; set; }
    public HashSet<Guid> Selection { get; } = [];
    public Reference? Primary => Board.References.LastOrDefault(r => Selection.Contains(r.Id));
    public bool Original { get; set; }
    public bool PickerActive { get; set; }
    public bool ReferenceOnly { get; set; }
    public bool Compact { get; set; }
    public Brush Background { get; set; } = Fill("#202020");
    public event Action? SelectionChanged;
    public event Action? Changed;
    public event Action<string>? Committed;
    public event Action<Point>? Picked;
    public event Action? HoverChanged;
    public event Action? RenderReady;
    public Point? Hover { get; private set; }

    public BoardCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    public static SolidColorBrush Fill(string value)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }

    Point World(Point point) => new((point.X - Board.OffsetX) / Board.Zoom, (point.Y - Board.OffsetY) / Board.Zoom);
    Point Screen(Point point) => new(point.X * Board.Zoom + Board.OffsetX, point.Y * Board.Zoom + Board.OffsetY);
    static Point Center(Reference r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
    static Point Rotate(Point p, Point c, double angle)
    {
        if (angle == 0) return p;
        var (s, k) = Math.SinCos(angle * Math.PI / 180);
        return new Point(c.X + (p.X - c.X) * k - (p.Y - c.Y) * s, c.Y + (p.X - c.X) * s + (p.Y - c.Y) * k);
    }
    static Point Local(Reference r, Point world) => Rotate(world, Center(r), -r.Angle) - new Vector(r.X, r.Y);
    static Point Corner(Reference r, double u, double v) => Rotate(new Point(r.X + r.Width * u, r.Y + r.Height * v), Center(r), r.Angle);

    public Rect Bounds(Reference r)
    {
        if (r.Angle == 0) return new Rect(r.X, r.Y, r.Width, r.Height);
        var (sin, cos) = Math.SinCos(r.Angle * Math.PI / 180);
        var c = Center(r);
        double w = Math.Abs(cos) * r.Width + Math.Abs(sin) * r.Height;
        double h = Math.Abs(sin) * r.Width + Math.Abs(cos) * r.Height;
        return new Rect(c.X - w / 2, c.Y - h / 2, w, h);
    }

    public Rect ViewRect => new(World(new Point(0, 0)), World(new Point(ActualWidth, ActualHeight)));
    public Reference? Hit(Point p)
    {
        Point world = World(p);
        return Board.References.LastOrDefault(r =>
        {
            var local = Local(r, world);
            return local.X >= 0 && local.Y >= 0 && local.X < r.Width && local.Y < r.Height;
        });
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Background, null, new Rect(RenderSize));
        Rect view = ViewRect;
        dc.PushTransform(new MatrixTransform(Board.Zoom, 0, 0, Board.Zoom, Board.OffsetX, Board.OffsetY));
        var visible = Board.References.Where(r => view.IntersectsWith(Bounds(r))).ToArray();
        double maxTier = Math.Sqrt(15_000_000d / Math.Max(1, visible.Length));
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var tiers = new Dictionary<string, int>();
        foreach (var r in visible)
        {
            double size = Math.Min(maxTier, Math.Max(r.Width / r.Crop.Width, r.Height / r.Crop.Height) * Board.Zoom * dpi * 1.35);
            int tier = size switch { <= 32 => 32, <= 64 => 64, <= 128 => 128, <= 256 => 256, <= 512 => 512, <= 1024 => 1024, <= 1800 => 1800, _ => 2800 };
            tiers[r.Asset] = Math.Max(tiers.GetValueOrDefault(r.Asset), tier);
        }
        foreach (var r in visible)
        {
            var source = GetSource(r, tiers[r.Asset]);
            var bitmap = Display(r, source);
            dc.PushTransform(new TranslateTransform(r.X, r.Y));
            dc.PushTransform(new RotateTransform(r.Angle, r.Width / 2, r.Height / 2));
            var rect = new Rect(0, 0, r.Width, r.Height);
            if (bitmap == null)
                dc.DrawRectangle(errors.ContainsKey(r.Asset) ? Fail : Placeholder, null, rect);
            else
            {
                double w = r.Width / r.Crop.Width, h = r.Height / r.Crop.Height;
                dc.PushClip(new RectangleGeometry(rect));
                bool flipX = !Original && r.Study.FlipX, flipY = !Original && r.Study.FlipY;
                dc.PushTransform(new ScaleTransform(flipX ? -1 : 1, flipY ? -1 : 1, r.Width / 2, r.Height / 2));
                dc.DrawImage(bitmap, new Rect(-r.Crop.Left * w, -r.Crop.Top * h, w, h));
                dc.Pop();
                dc.Pop();
            }
            if (!Original && (r.Study.GridColumns > 1 || r.Study.GridRows > 1))
            {
                dc.PushOpacity(r.Study.GridOpacity);
                var pen = new Pen(r.Study.GridDark ? GridDark : GridLight, 1 / Board.Zoom);
                for (int i = 1; i < r.Study.GridColumns; i++)
                {
                    double x = r.Width * i / r.Study.GridColumns;
                    dc.DrawLine(pen, new Point(x, 0), new Point(x, r.Height));
                }
                for (int i = 1; i < r.Study.GridRows; i++)
                {
                    double y = r.Height * i / r.Study.GridRows;
                    dc.DrawLine(pen, new Point(0, y), new Point(r.Width, y));
                }
                dc.Pop();
            }
            dc.Pop();
            dc.Pop();
        }
        dc.Pop();

        if (!ReferenceOnly && !Compact)
        {
            // A small dot marks references whose look differs from the original, so a filter is never forgotten.
            if (!Original)
                foreach (var r in visible.Where(r => r.Study.Visible))
                {
                    Point corner = Screen(Corner(r, 1, 0));
                    Point inward = Screen(Corner(r, 0, 1));
                    Vector toward = inward - corner;
                    if (toward.Length < 40) continue;
                    toward.Normalize();
                    dc.DrawEllipse(Edge, BadgeRing, corner + toward * 11, 4.5, 4.5);
                }
            foreach (var r in Board.References.Where(r => Selection.Contains(r.Id) && view.IntersectsWith(Bounds(r))))
            {
                var corners = new[] { Screen(Corner(r, 0, 0)), Screen(Corner(r, 1, 0)), Screen(Corner(r, 1, 1)), Screen(Corner(r, 0, 1)) };
                for (int i = 0; i < 4; i++) dc.DrawLine(Perimeter, corners[i], corners[(i + 1) % 4]);
                if (r.Locked)
                {
                    Point at = corners[0] + new Vector(13, 15);
                    dc.DrawRoundedRectangle(Handle, LockStroke, new Rect(at.X - 9, at.Y - 11, 18, 19), 4, 4);
                    dc.PushTransform(new TranslateTransform(at.X, at.Y + 1));
                    dc.DrawGeometry(null, LockStroke, LockShape);
                    dc.DrawRectangle(BadgeInk, null, new Rect(-4.5, -1.5, 9, 6.5));
                    dc.Pop();
                    continue;
                }
                if (r == Primary && Selection.Count == 1 && !PickerActive)
                {
                    Point resize = corners[2];
                    Point rotate = Rotate(Screen(Corner(r, .5, 0)) - new Vector(0, 24), Screen(Corner(r, .5, 0)), r.Angle);
                    dc.DrawLine(Perimeter, Screen(Corner(r, .5, 0)), rotate);
                    dc.DrawEllipse(Handle, null, rotate, 4, 4);
                    dc.DrawRectangle(Handle, null, new Rect(resize.X - 4, resize.Y - 4, 8, 8));
                }
            }
        }
        if (gesture == Gesture.Marquee)
        {
            var fill = Fill("#26E0E0E0");
            dc.DrawRectangle(fill, Perimeter, new Rect(start, current));
        }
        if (Original && !ReferenceOnly)
        {
            var text = new FormattedText("Original", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                LabelFace, 12, Handle, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var pill = new Rect(12, 12, text.Width + 20, text.Height + 8);
            dc.DrawRoundedRectangle(Label, Perimeter, pill, 6, 6);
            dc.DrawText(text, new Point(pill.X + 10, pill.Y + 4));
        }
    }

    Decoded? GetSource(Reference r, int tier = 0)
    {
        if (decoded.TryGetValue(r.Asset, out var source))
        {
            decoded[r.Asset] = source with { Age = ++clock };
            int dimension = Math.Max(source.Source.Width, source.Source.Height);
            if (tier > 0 && Math.Min(dimension, tier) != Math.Min(dimension, source.Tier) && loading.Count < 10 &&
                (tier > source.Tier || tier * 2 < source.Tier))
                _ = GetSourceAsync(r.Asset, tier);
            return source.Source;
        }
        if (loading.Count < 10 && !errors.ContainsKey(r.Asset))
            _ = GetSourceAsync(r.Asset, tier == 0 ? 512 : tier);
        return null;
    }

    async Task<Decoded?> GetSourceAsync(string asset, int tier = 0)
    {
        if (decoded.TryGetValue(asset, out var entry) && (tier == 0 || entry.Tier == tier)) return entry.Source;
        if (loading.TryGetValue(asset, out var pending)) return await Tolerate(pending);
        if (tier == 0) tier = ImageFiles.PreviewSize;
        Task<Decoded> work = Load(asset, tier);
        loading[asset] = work;
        int generation = lastAccessGeneration;
        try
        {
            var ready = await work;
            if (generation != lastAccessGeneration) return ready;
            decoded[asset] = new Cached(asset, ready, tier, ++clock);
            Trim();
            InvalidateVisual();
            RenderReady?.Invoke();
            return ready;
        }
        catch (Exception ex)
        {
            if (generation == lastAccessGeneration && !decoded.ContainsKey(asset)) errors[asset] = ex.Message;
            InvalidateVisual();
            RenderReady?.Invoke();
            return null;
        }
        finally
        {
            loading.Remove(asset);
            if (generation != lastAccessGeneration) InvalidateVisual();
        }
    }

    static async Task<Decoded?> Tolerate(Task<Decoded> pending)
    {
        try { return await pending; }
        catch { return null; }
    }

    async Task<Decoded> Load(string asset, int size)
    {
        await decoders.WaitAsync();
        try { return await Task.Run(() => ImageFiles.Load(Storage!.AssetPath(asset), size, size > 0)); }
        finally { decoders.Release(); }
    }

    BitmapSource? Display(Reference r, Decoded? source)
    {
        if (source == null) return null;
        Study key = r.Study.PixelKey();
        if (Original || key == new Study()) return source.Bitmap;
        if (rendered.TryGetValue(r.Id, out var image) && image.Key == key && image.Input == source.Raster)
        {
            rendered[r.Id] = image with { Age = ++clock };
            return image.Bitmap;
        }
        ScheduleFilter(r, source, key);
        return image?.Bitmap ?? source.Bitmap;
    }

    void ScheduleFilter(Reference r, Decoded source, Study key)
    {
        if (filterErrors.GetValueOrDefault(r.Id) == key) return;
        filterErrors.Remove(r.Id);
        var existing = filtering.GetValueOrDefault(r.Id);
        if (existing.Key == key && existing.Input == source.Raster) return;
        existing.Cancel?.Cancel();
        var cancel = new CancellationTokenSource();
        filtering[r.Id] = (key, source.Raster, cancel);
        _ = FilterAsync(r.Id, source.Raster, key, cancel);
    }

    async Task FilterAsync(Guid id, Raster source, Study key, CancellationTokenSource cancel)
    {
        try
        {
            await processors.WaitAsync(cancel.Token);
            try
            {
                var ready = await Task.Run(() =>
                {
                    var raster = Filters.Apply(source, key, cancel.Token);
                    return (Raster: raster, Bitmap: ImageFiles.Bitmap(raster));
                }, cancel.Token);
                if (cancel.IsCancellationRequested) return;
                rendered[id] = new Rendered(key, source, ready.Bitmap, ready.Raster, ++clock);
                Trim();
                InvalidateVisual();
                RenderReady?.Invoke();
            }
            finally { processors.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            filterErrors[id] = key;
            RenderReady?.Invoke();
        }
        finally
        {
            if (filtering.TryGetValue(id, out var running) && running.Cancel == cancel)
                filtering.Remove(id);
            cancel.Dispose();
        }
    }

    void Trim()
    {
        // Large visible boards trade preview resolution for a bounded working set.
        long bytes = decoded.Values.Sum(v => (long)v.Source.Raster.Bytes.Length * 2) + rendered.Values.Sum(v => (long)v.Raster.Bytes.Length * 2);
        const long budget = 384L * 1024 * 1024;
        if (bytes <= budget) return;
        var visible = Board.References.Where(r => ViewRect.IntersectsWith(Bounds(r))).ToArray();
        var active = visible.Select(r => r.Asset).ToHashSet();
        var activeIds = visible.Select(r => r.Id).ToHashSet();
        foreach (var item in rendered.Where(e => !activeIds.Contains(e.Key)).OrderBy(e => e.Value.Age).ToArray())
        {
            rendered.Remove(item.Key);
            if ((bytes -= item.Value.Raster.Bytes.Length * 2L) <= budget) return;
        }
        foreach (var item in decoded.Values.Where(item => !active.Contains(item.Asset)).OrderBy(item => item.Age).ToArray())
        {
            decoded.Remove(item.Asset);
            if ((bytes -= item.Source.Raster.Bytes.Length * 2L) <= budget) return;
        }
    }

    public void ClearCaches()
    {
        lastAccessGeneration++;
        foreach (var filter in filtering.Values) filter.Cancel.Cancel();
        decoded.Clear();
        rendered.Clear();
        errors.Clear();
        filterErrors.Clear();
        sampled = null;
    }

    public string? ImageIssue(Reference reference) => errors.GetValueOrDefault(reference.Asset) ??
        (filterErrors.GetValueOrDefault(reference.Id) == reference.Study.PixelKey() ? "The filtered image couldn’t be displayed." : null);

    public (Raster Raster, string Info)? Inspection(Reference r, bool original)
    {
        var source = GetSource(r);
        if (source == null) return null;
        var found = rendered.GetValueOrDefault(r.Id);
        if (!original && r.Study.PixelKey() != new Study() && (found?.Key != r.Study.PixelKey() || found.Input != source.Raster)) return null;
        return (!original && r.Study.PixelKey() != new Study() ? found!.Raster : source.Raster, source.ColorInfo);
    }

    sealed record FullSample(string Asset, Study Study, Raster Raster);
    FullSample? sampled;
    public sealed record Sample(Rgb? Color, Raster Raster, int X, int Y, string Name);

    static (int X, int Y) Pixel(Reference r, Point local, Raster raster, bool original)
    {
        double u = local.X / r.Width;
        double v = local.Y / r.Height;
        if (!original && r.Study.FlipX) u = 1 - u;
        if (!original && r.Study.FlipY) v = 1 - v;
        return (Math.Clamp((int)((r.Crop.Left + u * r.Crop.Width) * raster.Width), 0, raster.Width - 1),
                Math.Clamp((int)((r.Crop.Top + v * r.Crop.Height) * raster.Height), 0, raster.Height - 1));
    }

    public Sample? Preview(Point point, int size, bool original)
    {
        if (Hit(point) is not { } r) return null;
        var key = original ? new Study() : r.Study.PixelKey();
        var image = sampled is { } full && full.Asset == r.Asset && full.Study == key
            ? full.Raster : Inspection(r, original)?.Raster;
        if (image == null) return null;
        var (x, y) = Pixel(r, Local(r, World(point)), image, original);
        return new Sample(Pixels.Mean(image, x, y, size, r.Crop), image, x, y, r.Name);
    }

    public async Task<Sample?> SampleAt(Point point, int size, bool original)
    {
        if (Hit(point) is not { } r) return null;
        // Snapshot the hit and adjustments at keypress, even if the pointer moves while decoding.
        var local = Local(r, World(point));
        var snapshot = new Reference { Asset = r.Asset, Name = r.Name, Width = r.Width, Height = r.Height,
            Crop = r.Crop, Study = r.Study with { } };
        Study key = original ? new Study() : snapshot.Study.PixelKey();
        Raster image;
        if (sampled is { } full && full.Asset == r.Asset && full.Study == key)
            image = full.Raster;
        else
        {
            var preview = await GetSourceAsync(r.Asset);
            if (preview == null) throw new InvalidDataException(errors.GetValueOrDefault(r.Asset, "Image unavailable."));
            var input = preview.Width == preview.Raster.Width && preview.Height == preview.Raster.Height ? preview :
                await Load(r.Asset, 0);
            image = key == new Study() ? input.Raster :
                await Task.Run(() => Filters.Apply(input.Raster, key, scale: Math.Max(input.Width, input.Height) / (double)ImageFiles.PreviewSize));
            sampled = new FullSample(r.Asset, key, image);
        }
        var (x, y) = Pixel(snapshot, local, image, original);
        return new Sample(Pixels.Mean(image, x, y, size, snapshot.Crop), image, x, y, snapshot.Name);
    }

    public void Refresh() => InvalidateVisual();
}
