using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ars.Core;
using Microsoft.Win32;

namespace Ars;

public partial class MainWindow : Window
{
    const string FiltersList = "Image files|*.jpg;*.jpeg;*.png;*.webp;*.tiff;*.tif;*.bmp;*.gif";
    readonly string settingsPath;
    readonly string dataFolder;
    readonly string? launchFile;
    readonly Storage storage;
    readonly BoardCanvas canvas = new();
    History history = new();
    readonly Preferences prefs;
    readonly DispatcherTimer autosave;
    readonly DispatcherTimer syncStatus;
    Task recoveryWrite = Task.CompletedTask;
    SyncBridge? bridge;
    string? boardPath;
    string? savedSnapshot;
    bool dirty, busy, safeToClose, recoverEnabled = true, closing;
    bool inspector = true, colorMode, hidden, compact, fullscreen, clickThrough, picking;
    bool maximizedBeforeFullscreen;
    bool oldHidden;
    Study? studyClipboard;
    readonly List<(string Name, string Reason)> importFailures = [];
    Rect previousWindow;
    Board Board => canvas.Board;

    public MainWindow(string folder, string? launchFile)
    {
        InitializeComponent();
        this.launchFile = launchFile;
        dataFolder = folder;
        settingsPath = Path.Combine(folder, "Settings.json");
        storage = new Storage(folder);
        prefs = Preferences.Read(settingsPath);
        UpgradeShortcuts();
        canvas.Storage = storage;
        CanvasHost.Children.Insert(0, canvas);
        canvas.SelectionChanged += RefreshSelection;
        canvas.Changed += ViewChanged;
        canvas.Committed += Commit;
        canvas.RenderReady += QueueAnalysis;
        canvas.Picked += async point => await Pick(point);
        canvas.HoverChanged += PreviewColor;
        canvas.ContextMenuOpening += CanvasMenu;
        canvas.ContextMenu = CreateMenu();
        Closing += BeforeClose;
        Loaded += async (_, _) => await OnLoaded();
        SizeChanged += (_, _) => UpdateInspectorLayout();
        autosave = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, (_, _) => AutoSave(), Dispatcher);
        syncStatus = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => UpdateSyncButton(), Dispatcher);
        autosave.Start();
        syncStatus.Start();
        SetupColor();
        canvas.Background = CanvasBackgrounds[prefs.CanvasBackground].Fill;
        RefreshRecent();
        RefreshSelection();
        UpdateUi();
    }

    async Task OnLoaded()
    {
        if (prefs.RestoreMaximized) WindowState = WindowState.Maximized;
        bool recovered = false;
        if (storage.HasRecovery)
        {
            if (MessageBox.Show(this, "A recovery copy is available. Do you want to reopen it?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                try
                {
                    Board board = storage.Recover();
                    ResetBoard(board, board.RecoveryTarget);
                    dirty = true;
                    recovered = true;
                    Tell("Board recovered.");
                }
                catch (Exception ex)
                {
                    Tell("Recovery failed · " + ex.Message);
                    recoverEnabled = false;
                }
            }
            else
            {
                try { storage.ClearRecovery(); }
                catch (IOException ex) { Tell(ex.Message); }
            }
        }
        if (!recovered)
        {
            string? open = launchFile ?? prefs.LastBoard;
            if (!string.IsNullOrWhiteSpace(open) && File.Exists(open))
                await ReadBoard(open);
        }
        if (recoverEnabled && !storage.HasRecovery)
        {
            busy = true;
            var assets = Board.References.Select(r => r.Asset).ToArray();
            try { await Task.Run(() => storage.Prune(assets)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Tell(ex.Message); }
            finally { busy = false; }
        }
        if (prefs.SyncEnabled) StartSync();
        UpdateUi();
        canvas.Focus();
    }

    void Tell(string text)
    {
        Status.Text = text;
        Status.ToolTip = text;
        StatusDetails.Visibility = Visibility.Collapsed;
    }

    void UpdateUi()
    {
        BoardTitle.Text = (boardPath == null ? "Untitled Board" : Path.GetFileNameWithoutExtension(boardPath)) + (dirty ? " *" : "");
        Title = BoardTitle.Text + " — Artist Reference Studio";
        StatusZoom.Text = Board.Zoom.ToString("0.##%", System.Globalization.CultureInfo.CurrentCulture);
        int referenceCount = Board.References.Count;
        StatusSelection.Text = $"{referenceCount} {(referenceCount == 1 ? "reference" : "references")}" +
            (canvas.Selection.Count > 0 ? $" · {canvas.Selection.Count} selected" : "");
        Welcome.Visibility = Board.References.Count == 0 && !hidden && !compact ? Visibility.Visible : Visibility.Collapsed;
        Toolbar.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        // Compact mode keeps a small toolbar with the tools used while painting.
        FileGroup.Visibility = EditGroup.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        InspectorButton.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        ImportButton.ToolTip = $"Import images ({GestureLabel("Import")})";
        ClickThroughFrame.Visibility = clickThrough ? Visibility.Visible : Visibility.Collapsed;
        ClickThroughLabel.Text = $"Click-through on · {GestureLabel("ClickThrough")} to restore controls";
        OriginalButton.ToolTip = $"Compare with original · click to toggle or hold {GestureLabel("Original")} for a quick comparison";
        PaintButton.ToolTip = $"Painting Mode · always on top and compact ({GestureLabel("Painting")})";
        StatusBar.Visibility = hidden || compact ? Visibility.Collapsed : Visibility.Visible;
        TitleBar.Visibility = hidden || compact || !prefs.Borders ? Visibility.Collapsed : Visibility.Visible;
        UpdateInspectorLayout();
        canvas.ReferenceOnly = hidden;
        canvas.Compact = compact;
        canvas.Original = showOriginal;
        canvas.PickerActive = picker;
        SetActive(PickButton, picker);
        SetActive(OriginalButton, showOriginal);
        SetActive(PaintButton, painting);
        SetActive(InspectorButton, inspector && !hidden && !compact);
        SetActive(StudyTab, !colorMode);
        SetActive(ColorTab, colorMode);
        canvas.Refresh();
        UpdateSyncButton();
    }

    void UpdateInspectorLayout()
    {
        const double panelWidth = 326;
        bool visible = inspector && !hidden && !compact;
        bool docked = ActualWidth >= 620;
        InspectorShell.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        InspectorColumn.Width = new GridLength(visible && docked ? panelWidth : 0);
        Grid.SetColumn(InspectorShell, docked ? 1 : 0);
        InspectorShell.Width = docked ? double.NaN : Math.Min(panelWidth, Math.Max(0, ActualWidth - 24));
        InspectorShell.HorizontalAlignment = docked ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
    }

    static void SetActive(Button button, bool active) => StudioTheme.SetIsActive(button, active);

    bool showOriginal, picker;
    void ViewChanged()
    {
        StatusZoom.Text = Board.Zoom.ToString("0.##%");
        QueueAnalysis();
    }

    void RefreshSelection()
    {
        BuildStudy();
        if (colorMode) PopulateSwatches();
        QueueAnalysis();
        UpdateUi();
    }

    void Commit(string before)
    {
        string after = History.Capture(Board);
        if (before != after)
        {
            history.Remember(before, Board);
            dirty = true;
        }
        UpdateUi();
        RefreshStudyState();
        QueueAnalysis();
    }

    void Change(Action perform, bool rebuild = true)
    {
        string before = History.Capture(Board);
        perform();
        Commit(before);
        if (rebuild) RefreshSelection();
    }

    void RestoreHistory(bool forward)
    {
        if (history.Step(Board, forward) is not { } result) return;
        canvas.Board = result;
        dirty = true;
        RefreshSelection();
        UpdateUndoStatus();
    }

    void UpdateUndoStatus() => Tell("Board changes updated.");

    void ResetBoard(Board board, string? file)
    {
        canvas.ClearCaches();
        canvas.Board = board;
        history = new History();
        boardPath = file;
        prefs.LastBoard = file;
        savedSnapshot = null;
        dirty = false;
        canvas.SetSelection([]);
        UpdateUi();
    }

    async Task<bool> ConfirmReplace()
    {
        if (!dirty) return true;
        bool discard = false;
        const string title = "Save changes to the board?";
        var dialog = MakeDialog(title, 430, 175, closeOnEscape: false);
        dialog.WindowStyle = WindowStyle.None;
        dialog.SizeToContent = SizeToContent.Height;
        dialog.UseLayoutRounding = true;

        var content = new StackPanel { Margin = new Thickness(22, 18, 22, 16) };
        AddHeading(content, title);
        content.Children.Add(new TextBlock
        {
            Text = "Your changes will be lost if you don’t save.",
            Foreground = StudioTheme.Brush("MutedBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 20)
        });

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Style = (Style)FindResource("Quiet") };
        var dontSave = Small("Don't Save", () => { discard = true; dialog.DialogResult = true; });
        var save = Small("Save", () => dialog.DialogResult = true);
        save.Style = (Style)FindResource("PrimaryButton");
        save.MinWidth = 76;
        save.Margin = new Thickness(0);
        save.IsDefault = true;
        actions.Children.Add(cancel);
        actions.Children.Add(dontSave);
        actions.Children.Add(save);
        content.Children.Add(actions);

        dialog.Content = new Border
        {
            BorderBrush = StudioTheme.Brush("DividerBrush"),
            BorderThickness = new Thickness(1),
            Child = content
        };
        dialog.ContentRendered += (_, _) => save.Focus();
        if (dialog.ShowDialog() != true) return false;
        return discard || await SaveBoard(false);
    }

    async Task NewBoard()
    {
        if (busy || !await ConfirmReplace()) return;
        await FinishRecovery();
        ResetBoard(new Board(), null);
        Tell("New board created.");
    }

    async Task OpenDialog()
    {
        if (busy) return;
        var dialog = new OpenFileDialog { Title = "Open Board", Filter = "Artist Reference Studio boards|*.arsboard", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true || !await ConfirmReplace()) return;
        await ReadBoard(dialog.FileName);
    }

    async Task ReadBoard(string path)
    {
        if (busy) return;
        busy = true;
        Tell("Opening board…");
        try
        {
            var data = await Task.Run(() => storage.Open(path));
            await FinishRecovery();
            ResetBoard(data, path);
            AddRecent(path);
            Tell("Board opened.");
        }
        catch (Exception ex) { Tell("Couldn’t open board · " + ex.Message); }
        finally { busy = false; }
    }

    async Task<bool> SaveBoard(bool saveAs)
    {
        if (busy) return false;
        string? file = saveAs ? null : boardPath;
        if (file == null)
        {
            var dialog = new SaveFileDialog { Title = "Save Board", Filter = "Artist Reference Studio boards|*.arsboard", DefaultExt = ".arsboard",
                AddExtension = true, FileName = boardPath == null ? "Reference" : Path.GetFileNameWithoutExtension(boardPath) };
            if (dialog.ShowDialog(this) != true) return false;
            file = dialog.FileName;
        }
        busy = true;
        try
        {
            var snapshot = History.Capture(Board);
            var copy = JsonSerializer.Deserialize<Board>(snapshot)!;
            copy.RecoveryTarget = null;
            Tell("Saving…");
            await Task.Run(() => storage.Save(file, copy));
            boardPath = prefs.LastBoard = file;
            AddRecent(file);
            if (History.Capture(Board) == snapshot)
            {
                dirty = false;
                await FinishRecovery();
            }
            UpdateUi();
            Tell("Board saved.");
            return !dirty;
        }
        catch (Exception ex) { Tell("Couldn’t save board · " + ex.Message); return false; }
        finally { busy = false; }
    }

    void AutoSave()
    {
        if (!dirty || busy || closing || !recoverEnabled || !recoveryWrite.IsCompleted) return;
        var state = History.Capture(Board);
        if (savedSnapshot == state) return;
        var copy = JsonSerializer.Deserialize<Board>(state)!;
        copy.RecoveryTarget = boardPath;
        string recovery = History.Capture(copy);
        recoveryWrite = WriteRecovery(state, recovery);
    }

    async Task WriteRecovery(string state, string recovery)
    {
        try
        {
            await Task.Run(() => storage.SaveRecovery(recovery));
            savedSnapshot = state;
        }
        catch (Exception ex) { Tell("Autosave failed · " + ex.Message); }
    }

    async Task FinishRecovery()
    {
        await recoveryWrite;
        try { storage.ClearRecovery(); recoverEnabled = true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Tell(ex.Message); }
    }

    async void BeforeClose(object? sender, CancelEventArgs e)
    {
        if (safeToClose) return;
        e.Cancel = true;
        if (closing || busy) return;
        closing = true;
        try
        {
            // Let the original Closing event finish before showing the modal or closing again.
            await Dispatcher.Yield(DispatcherPriority.Normal);
            if (!await ConfirmReplace()) return;
            await FinishRecovery();
            SavePreferences();
            safeToClose = true;
            StopSync();
            UnregisterKeys();
            autosave.Stop();
            syncStatus.Stop();
            Close();
        }
        finally { closing = false; }
    }

    async void ImportClicked(object sender, RoutedEventArgs e) => await ImportDialog();
    async Task ImportDialog()
    {
        if (busy) return;
        var of = new OpenFileDialog { Title = "Import Images", Filter = FiltersList, Multiselect = true };
        if (of.ShowDialog(this) == true) await Import(of.FileNames);
    }

    void DragImages(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && !busy ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    async void DropImages(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        e.Handled = true;
        if (paths.Length == 1 && Path.GetExtension(paths[0]).Equals(".arsboard", StringComparison.OrdinalIgnoreCase))
        {
            if (await ConfirmReplace()) await ReadBoard(paths[0]);
        }
        else await Import(paths, e.GetPosition(canvas));
    }

    async Task Import(IEnumerable<string> files, Point? place = null)
    {
        if (busy) return;
        busy = true;
        try
        {
            Tell("Importing images…");
            var result = await Task.Run(() =>
            {
                var imported = new List<(string Asset, string Name, int Width, int Height)>();
                var failed = new List<(string Name, string Reason)>();
                foreach (var path in files)
                {
                    try
                    {
                        string key = storage.Import(path);
                        var read = ImageFiles.Load(storage.AssetPath(key), 256, false);
                        imported.Add((key, Path.GetFileName(path), read.Width, read.Height));
                    }
                    catch (Exception ex) { failed.Add((Path.GetFileName(path), ex.Message)); }
                }
                return (imported, failed);
            });
            Place(result.imported, place);
            importFailures.Clear();
            importFailures.AddRange(result.failed);
            if (result.failed.Count == 0) Tell($"Imported {result.imported.Count} {(result.imported.Count == 1 ? "reference" : "references")}.");
            else
            {
                Tell(result.failed.Count == 1
                    ? $"Imported {result.imported.Count} · {result.failed[0].Name} failed · {result.failed[0].Reason}"
                    : $"Imported {result.imported.Count}, {result.failed.Count} failed.");
                StatusDetails.Visibility = Visibility.Visible;
            }
        }
        finally { busy = false; }
    }

    async Task Paste()
    {
        if (busy) return;
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                await Import(Clipboard.GetFileDropList().Cast<string>());
                return;
            }
            // Browsers put a PNG on the clipboard next to the bitmap. The PNG keeps real transparency, while
            // the bitmap (CF_DIB) from Chrome and Edge often has every alpha byte at 0 and pastes invisible.
            if (ClipboardPng() is { } original)
            {
                using (original)
                    Place([(storage.Import(original, ".png"), "Clipboard", original.Width, original.Height)], null);
                Tell("Image pasted.");
                return;
            }
            if (Clipboard.GetImage() is not { } bitmap) { Tell("The clipboard contains no images."); return; }
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(Opaque(bitmap)));
            using (var stream = new MemoryStream())
            {
                png.Save(stream);
                stream.Position = 0;
                string key = storage.Import(stream, ".png");
                Place([(key, "Clipboard", bitmap.PixelWidth, bitmap.PixelHeight)], null);
            }
            Tell("Image pasted.");
        }
        catch (Exception ex) { Tell("Couldn’t paste image · " + ex.Message); }
    }

    sealed class ClipboardBytes(byte[] data, int width, int height) : MemoryStream(data, false)
    {
        public int Width { get; } = width;
        public int Height { get; } = height;
    }

    // Returns the clipboard's PNG data (format "PNG", written by Chrome, Edge and Firefox), or null.
    static ClipboardBytes? ClipboardPng()
    {
        IDataObject? data;
        try { data = Clipboard.GetDataObject(); } catch (Exception) { return null; }
        if (data == null) return null;
        foreach (string format in new[] { "PNG", "image/png" })
        {
            try
            {
                if (!data.GetDataPresent(format) || data.GetData(format) is not MemoryStream source || source.Length < 8) continue;
                byte[] bytes = source.ToArray();
                var frame = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                if (frame.PixelWidth > 0 && frame.PixelHeight > 0) return new ClipboardBytes(bytes, frame.PixelWidth, frame.PixelHeight);
            }
            catch (Exception) { /* Unreadable data: try the next format, then the bitmap. */ }
        }
        return null;
    }

    // A 32-bit bitmap whose alpha bytes are all 0 has no transparency at all, just an unused channel.
    static BitmapSource Opaque(BitmapSource source)
    {
        BitmapSource bgra = source.Format == PixelFormats.Bgra32 ? source : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int stride = bgra.PixelWidth * 4;
        var pixels = new byte[stride * bgra.PixelHeight];
        bgra.CopyPixels(pixels, stride, 0);
        for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] != 0) return source;
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        var opaque = BitmapSource.Create(bgra.PixelWidth, bgra.PixelHeight, source.DpiX, source.DpiY, PixelFormats.Bgra32, null, pixels, stride);
        opaque.Freeze();
        return opaque;
    }

    void Place(List<(string Asset, string Name, int Width, int Height)> images, Point? drop)
    {
        if (images.Count == 0) return;
        string before = History.Capture(Board);
        var place = canvas.Placement(drop);
        double s = Math.Clamp(445 / Board.Zoom, 8, 100_000);
        int columns = images.Count == 1 ? 1 : Math.Min(5, (int)Math.Ceiling(Math.Sqrt(images.Count)));
        var added = new List<Guid>();
        for (int i = 0; i < images.Count && Board.References.Count < 5000; i++)
        {
            var data = images[i];
            double scale = s / Math.Max(data.Width, data.Height);
            double w = Math.Max(1, data.Width * scale), h = Math.Max(1, data.Height * scale);
            var r = new Reference { Asset = data.Asset, Name = data.Name, Width = w, Height = h,
                X = place.X + (i % columns - (columns - 1) / 2d) * (s * 1.08) - w / 2,
                Y = place.Y + (i / columns - (Math.Ceiling(images.Count / (double)columns) - 1) / 2) * s * 1.08 - h / 2 };
            Board.References.Add(r);
            added.Add(r.Id);
        }
        canvas.SetSelection(added);
        if (drop == null && images.Count > 1) canvas.Fit();
        Commit(before);
    }

    void FitClicked(object sender, RoutedEventArgs e) => canvas.Fit();
    void UndoClicked(object sender, RoutedEventArgs e) => RestoreHistory(false);
    void RedoClicked(object sender, RoutedEventArgs e) => RestoreHistory(true);

    void BoardMenu(object sender, RoutedEventArgs e)
    {
        SetMenu((Button)sender,
            Entry("New Board", async () => await NewBoard(), GestureLabel("New")),
            Entry("Open…", async () => await OpenDialog(), GestureLabel("Open")),
            Entry("Save", async () => await SaveBoard(false), GestureLabel("Save")),
            Entry("Save As…", async () => await SaveBoard(true), GestureLabel("SaveAs")),
            RecentMenu(),
            new Separator(), Entry("Paste Image", async () => await Paste(), GestureLabel("Paste")));
    }

    // Keep the original keys for existing settings files.
    static readonly Dictionary<string, (string Label, Brush Fill)> CanvasBackgrounds = new()
    {
        ["Scuro"] = ("Dark", BoardCanvas.Fill("#202020")),
        ["Grigio medio"] = ("Medium Gray", BoardCanvas.Fill("#777777")),
        ["Chiaro"] = ("Light", BoardCanvas.Fill("#C6C6C6"))
    };

    void SetCanvasBackground(string name)
    {
        prefs.CanvasBackground = name;
        canvas.Background = CanvasBackgrounds[name].Fill;
        canvas.Refresh();
        StorePrefs();
    }

    IEnumerable<string> RecentFiles() => prefs.RecentBoards.Where(File.Exists).Take(6);

    void AddRecent(string path)
    {
        prefs.RecentBoards.RemoveAll(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase));
        prefs.RecentBoards.Insert(0, path);
        if (prefs.RecentBoards.Count > 10) prefs.RecentBoards.RemoveRange(10, prefs.RecentBoards.Count - 10);
        RefreshRecent();
    }

    async Task OpenRecent(string path)
    {
        if (busy || !await ConfirmReplace()) return;
        await ReadBoard(path);
    }

    MenuItem RecentMenu()
    {
        var files = RecentFiles().ToArray();
        var menu = new MenuItem { Header = "Recent Boards", IsEnabled = files.Length > 0 };
        SetMenuEntries(menu, files.Select(path => (Control)Entry(Path.GetFileNameWithoutExtension(path), async () => await OpenRecent(path))).ToArray());
        return menu;
    }

    void RefreshRecent()
    {
        RecentList.Children.Clear();
        foreach (string path in RecentFiles().Take(4))
        {
            var button = new Button { Style = (Style)FindResource("Quiet"), HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(-8, 0, 0, 0), Padding = new Thickness(8, 3, 8, 3), ToolTip = path,
                Content = new TextBlock { Text = Path.GetFileNameWithoutExtension(path), TextTrimming = TextTrimming.CharacterEllipsis } };
            button.Click += async (_, _) => await OpenRecent(path);
            RecentList.Children.Add(button);
        }
        RecentPanel.Visibility = RecentList.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void ShowImportFailures(object sender, RoutedEventArgs e)
    {
        if (importFailures.Count == 0) return;
        var dialog = MakeDialog("Import Failed", 520, 360);
        var area = new DockPanel { Margin = new Thickness(16) };
        var close = Small("Close", dialog.Close);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(close, Dock.Bottom);
        area.Children.Add(close);
        var title = new TextBlock { Text = $"Files that couldn’t be imported ({importFailures.Count})", FontSize = 15, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(title, Dock.Top);
        area.Children.Add(title);
        var list = new StackPanel();
        foreach (var (name, reason) in importFailures)
        {
            list.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0) });
            list.Children.Add(new TextBlock { Text = reason, Foreground = StudioTheme.Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap,
                FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
        }
        area.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = area;
        dialog.ShowDialog();
    }

    void ZoomMenu(object sender, RoutedEventArgs e)
    {
        void ZoomTo(double zoom) => canvas.ZoomAt(zoom / Board.Zoom);
        SetMenu((Button)sender,
            Entry("Fit", canvas.Fit, GestureLabel("Fit")),
            new Separator(),
            Entry("50%", () => ZoomTo(.5)),
            Entry("100%", () => ZoomTo(1)),
            Entry("200%", () => ZoomTo(2)),
            Entry("400%", () => ZoomTo(4)),
            new Separator(),
            Entry("Zoom In", () => canvas.ZoomAt(1.25), GestureLabel("ZoomIn")),
            Entry("Zoom Out", () => canvas.ZoomAt(.8), GestureLabel("ZoomOut")));
    }

    static MenuItem Entry(string label, Action action, string gesture = "", bool active = true, bool? tick = null)
    {
        var item = new MenuItem { Header = label, InputGestureText = gesture, IsEnabled = active };
        if (tick.HasValue) { item.IsCheckable = true; item.IsChecked = tick.Value; }
        item.Click += (_, _) => action();
        return item;
    }

    void SetMenu(Button owner, params Control[] children)
    {
        var menu = CreateMenu();
        menu.PlacementTarget = owner;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.VerticalOffset = 3;
        SetMenuEntries(menu, children);
        owner.ContextMenu = menu;
        menu.IsOpen = true;
    }

    ContextMenu CreateMenu() => new()
    {
        FontFamily = FontFamily,
        FontSize = FontSize,
        Style = (Style)FindResource("AppMenu")
    };

    void SetMenuEntries(ItemsControl menu, params Control[] entries)
    {
        menu.Items.Clear();
        foreach (var entry in entries)
        {
            entry.Style = (Style)FindResource(entry is Separator ? "AppMenuSeparator" : "AppMenuItem");
            menu.Items.Add(entry);
        }
    }

    IEnumerable<Reference> Selected() => Board.References.Where(r => canvas.Selection.Contains(r.Id));

    void CanvasMenu(object sender, ContextMenuEventArgs e)
    {
        Point location = Mouse.GetPosition(canvas);
        var hit = canvas.Hit(location);
        if (hit != null && !canvas.Selection.Contains(hit.Id)) canvas.Select(hit, false);
        bool any = canvas.Selection.Count > 0, multi = canvas.Selection.Count > 1;
        var align = new MenuItem { Header = "Align / Distribute", IsEnabled = multi };
        var alignmentCommands = new[] { ("Left", true, 0), ("Horizontal Centers", true, 1), ("Right", true, 2),
            ("Top", false, 0), ("Vertical Centers", false, 1), ("Bottom", false, 2), ("Distribute Horizontally", true, 3),
            ("Distribute Vertically", false, 3) };
        SetMenuEntries(align, alignmentCommands.Select(command =>
        {
            var (label, axis, mode) = command;
            return Entry(label, () => Align(axis, mode), active: mode != 3 || canvas.Selection.Count >= 3);
        }).ToArray());
        SetMenuEntries(canvas.ContextMenu!,
            Entry("Fit", canvas.Fit),
            Entry("Sample Color Here", async () => await Pick(location), active: hit != null),
            new Separator(),
            Entry("Group", Group, GestureLabel("Group"), multi),
            Entry("Ungroup", Ungroup, GestureLabel("Ungroup"), Selected().Any(r => r.Group != null)),
            Entry("Select Single Reference", () => { if (hit != null) canvas.Select(hit, false, true); }, active: hit != null),
            align,
            Entry("Arrange in Grid", Arrange, GestureLabel("Arrange"), Board.References.Count > 1),
            Entry("Lock Position", ToggleLock, GestureLabel("Lock"), any, any && Selected().All(r => r.Locked)),
            new Separator(),
            Entry("Copy Adjustments", CopyStudy, GestureLabel("CopyStudy"), canvas.Primary != null),
            Entry("Paste Adjustments", PasteStudy, GestureLabel("PasteStudy"), any && studyClipboard != null),
            new Separator(),
            Entry("Bring to Front", () => Order(true), active: any),
            Entry("Send to Back", () => Order(false), active: any),
            Entry("Duplicate", Duplicate, GestureLabel("Duplicate"), any),
            Entry("Delete", DeleteSelected, GestureLabel("Delete"), any));
    }

    void Group()
    {
        if (canvas.Selection.Count < 2) return;
        Change(() =>
        {
            Guid group = Guid.NewGuid();
            foreach (var r in Selected()) r.Group = group;
        });
    }

    void Ungroup()
    {
        var groups = Selected().Where(r => r.Group.HasValue).Select(r => r.Group).ToHashSet();
        if (groups.Count == 0) return;
        Change(() =>
        {
            foreach (var r in Board.References.Where(r => groups.Contains(r.Group))) r.Group = null;
        });
    }

    void DeleteSelected() => Change(() =>
    {
        Board.References.RemoveAll(r => canvas.Selection.Contains(r.Id));
        canvas.SetSelection([]);
    });

    void Duplicate() => Change(() =>
    {
        var copies = Selected().Select(r => JsonSerializer.Deserialize<Reference>(JsonSerializer.Serialize(r))!).ToArray();
        var groups = new Dictionary<Guid, Guid>();
        foreach (var r in copies)
        {
            r.Id = Guid.NewGuid();
            if (r.Group is Guid old)
            {
                if (!groups.TryGetValue(old, out Guid id)) groups[old] = id = Guid.NewGuid();
                r.Group = id;
            }
            r.X += 24 / Board.Zoom;
            r.Y += 24 / Board.Zoom;
            Board.References.Add(r);
        }
        canvas.SetSelection(copies.Select(r => r.Id));
    });

    void Order(bool front) => Change(() =>
    {
        var items = Selected().ToArray();
        Board.References.RemoveAll(canvasSelected);
        if (front) Board.References.AddRange(items);
        else Board.References.InsertRange(0, items);
        bool canvasSelected(Reference r) => canvas.Selection.Contains(r.Id);
    });

    void Align(bool horizontal, int mode) => Change(() =>
    {
        var items = Selected().Where(r => !r.Locked).Select(r =>
        {
            Rect b = canvas.Bounds(r);
            return (r, start: horizontal ? b.Left : b.Top, size: horizontal ? b.Width : b.Height);
        }).OrderBy(x => x.start).ToArray();
        if (items.Length < (mode == 3 ? 3 : 2)) return;
        double a = items.Min(x => x.start), b = items.Max(x => x.start + x.size);
        double gap = (b - a - items.Sum(x => x.size)) / (items.Length - 1);
        double running = a;
        foreach (var item in items)
        {
            double target = mode switch { 0 => a, 1 => (a + b - item.size) / 2, 2 => b - item.size, _ => running };
            if (horizontal) item.r.X += target - item.start;
            else item.r.Y += target - item.start;
            running += item.size + gap;
        }
    });

    /// <summary>Packs the selection (or the whole board) into rows. Groups move as one block; locked references stay put.</summary>
    void Arrange()
    {
        var source = canvas.Selection.Count > 1 ? Selected().ToArray() : Board.References.ToArray();
        var units = source.GroupBy(r => r.Group ?? r.Id)
            .Select(g => Board.References.Where(r => g.Key == (r.Group ?? r.Id)).ToArray())
            .Where(members => members.All(r => !r.Locked))
            .ToArray();
        if (units.Length < 2)
        {
            Tell(source.Any(r => r.Locked) ? "Unlock references before arranging them." : "Select at least two references to arrange.");
            return;
        }
        var boxes = units.Select(members =>
        {
            Rect bounds = canvas.Bounds(members[0]);
            foreach (var r in members.Skip(1)) bounds.Union(canvas.Bounds(r));
            return (bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }).ToArray();
        var sizes = boxes.Select(b => Math.Max(b.Width, b.Height)).Order().ToArray();
        double gap = sizes[sizes.Length / 2] * .04;
        Change(() =>
        {
            var spots = Layout.Pack(boxes, gap);
            for (int i = 0; i < units.Length; i++)
                foreach (var r in units[i])
                {
                    r.X += spots[i].X - boxes[i].X;
                    r.Y += spots[i].Y - boxes[i].Y;
                }
        }, false);
        if (canvas.Selection.Count > 1) canvas.Fit();
        else canvas.FitAll();
        Tell($"Arranged {units.Length} items.");
    }

    void ToggleLock()
    {
        var items = Selected().ToArray();
        if (items.Length == 0) return;
        bool lockAll = items.Any(r => !r.Locked);
        Change(() => { foreach (var r in items) r.Locked = lockAll; }, false);
        canvas.Refresh();
        Tell(lockAll ? "Position locked · you can still edit adjustments." : "Position unlocked.");
    }

    void CopyStudy()
    {
        if (canvas.Primary is not { } r) return;
        studyClipboard = r.Study with { };
        Tell("Copied adjustments from " + r.Name + ".");
    }

    void PasteStudy()
    {
        if (studyClipboard is not { } study || canvas.Selection.Count == 0) return;
        int count = canvas.Selection.Count;
        Change(() => { foreach (var r in Selected()) r.Study = study with { }; });
        Tell(count == 1 ? "Adjustments pasted." : $"Pasted adjustments to {count} references.");
    }

    void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) MaximizeWindow(sender, e);
        else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
    void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void MaximizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void CloseWindow(object sender, RoutedEventArgs e) => Close();

    Button Small(string text, Action action)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => action();
        return button;
    }
}
