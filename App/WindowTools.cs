using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using Ars.Core;

namespace Ars;

sealed class Preferences
{
    const int DefaultSampleArea = 5;
    public static ReadOnlySpan<int> SampleAreas => [1, 3, 5, 11, 31];

    public bool Topmost { get; set; }
    public bool Borders { get; set; } = true;
    public bool RestoreMaximized { get; set; }
    public bool SyncEnabled { get; set; }
    public bool SyncFileEnabled { get; set; }
    public double Opacity { get; set; } = 1;
    /// <summary>The pairing code in memory. On disk only <see cref="ProtectedToken"/> is written.</summary>
    [JsonIgnore] public string Token { get; set; } = PairingCode.New();
    /// <summary>The pairing code encrypted for the current Windows user (DPAPI), in Base64.</summary>
    public string? ProtectedToken { get; set; }
    /// <summary>Plain code from versions up to 1.1.5, read once and then replaced by <see cref="ProtectedToken"/>.
    /// Written again only if Windows can't encrypt, so pairing is never lost.</summary>
    [JsonPropertyName("Token"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PlainToken { get; set; }
    string? sealedToken;
    public string? LastBoard { get; set; }
    public int[]? Placement { get; set; }
    public List<Rgb> PickerHistory { get; set; } = [];
    public Dictionary<string, string> Shortcuts { get; set; } = [];
    public int ShortcutDefaultsVersion { get; set; }
    public bool SampleOriginal { get; set; }
    public int SampleArea { get; set; } = DefaultSampleArea;
    public string CanvasBackground { get; set; } = "Scuro";
    public List<string> RecentBoards { get; set; } = [];
    public Dictionary<string, bool> Sections { get; set; } = [];

    public static Preferences Read(string path)
    {
        try
        {
            var result = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? new Preferences();
            string? code = PairingCode.Unprotect(result.ProtectedToken) ?? result.PlainToken;
            result.Token = PairingCode.Valid(code) ? code! : PairingCode.New();
            result.Shortcuts ??= [];
            result.PickerHistory ??= [];
            result.RecentBoards ??= [];
            result.Sections ??= [];
            if (!SampleAreas.Contains(result.SampleArea)) result.SampleArea = DefaultSampleArea;
            if (result.CanvasBackground is not ("Scuro" or "Grigio medio" or "Chiaro")) result.CanvasBackground = "Scuro";
            result.Opacity = Math.Clamp(result.Opacity, .2, 1);
            return result;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new Preferences(); }
    }

    /// <summary>Encrypts the current code before saving. Repeated saves reuse the encrypted value.</summary>
    public void Seal()
    {
        if (sealedToken == Token && (ProtectedToken != null || PlainToken != null)) return;
        ProtectedToken = PairingCode.Protect(Token);
        PlainToken = ProtectedToken == null ? Token : null;
        sealedToken = Token;
    }
}

public partial class MainWindow
{
    sealed record Shortcut(string Id, string Title, string Default, Action Run, bool Global = false);
    List<Shortcut>? definitions;
    List<Shortcut> Keys => definitions ??=
    [
        new("SampleGlobal", "Sample Under Cursor", "Alt", SampleGlobal, true),
        new("Topmost", "Always on Top", "Ctrl+Alt+T", ToggleTopmost, true),
        new("ClickThrough", "Toggle Click-Through", "Ctrl+Alt+F10", ToggleClickThrough, true),
        new("Gray", "Grayscale", "G", () => EditAll(s => !s.Gray, (s, on) => s.Gray = on)),
        new("Poster", "Posterize", "P", () => EditAll(s => s.Posterize == 0, (s, on) => s.Posterize = on ? 4 : 0)),
        new("Flip", "Flip Horizontal", "Shift+R", FlipSelection),
        new("Rotate", "Rotate 90° Clockwise", "R", () => RotateSelection(false)),
        new("ResetRotation", "Reset Rotation to 0°", "Escape", () => RotateSelection(true)),
        new("FlipY", "Flip Vertical", "V", () => EditAll(s => !s.FlipY, (s, on) => s.FlipY = on)),
        new("Squint", "Squint Mode", "Q", () => EditAll(s => !s.Squint, (s, on) => s.Squint = on)),
        new("Picker", "Eyedropper", "I", TogglePicker),
        new("Original", "Compare with Original (hold)", "O", () => SetOriginal(!showOriginal, true)),
        new("CopyStudy", "Copy Adjustments", "Ctrl+Shift+C", CopyStudy),
        new("PasteStudy", "Paste Adjustments", "Ctrl+Shift+V", PasteStudy),
        new("Lock", "Toggle Position Lock", "Ctrl+L", ToggleLock),
        new("Arrange", "Arrange in Grid", "Ctrl+Shift+A", Arrange),
        new("Painting", "Painting Mode", "Ctrl+M", TogglePainting),
        new("Interface", "Toggle Interface", "Tab", ToggleInterface),
        new("Fit", "Fit", "F", canvas.Fit),
        new("ZoomIn", "Zoom In", "Ctrl+Add", () => canvas.ZoomAt(1.25)),
        new("ZoomOut", "Zoom Out", "Ctrl+Subtract", () => canvas.ZoomAt(.8)),
        new("Fullscreen", "Fullscreen", "F11", ToggleFullscreen),
        new("New", "New Board", "Ctrl+N", async () => await NewBoard()),
        new("Open", "Open Board", "Ctrl+O", async () => await OpenDialog()),
        new("Save", "Save Board", "Ctrl+S", async () => await SaveBoard(false)),
        new("SaveAs", "Save As", "Ctrl+Shift+S", async () => await SaveBoard(true)),
        new("Import", "Import images", "Ctrl+I", async () => await ImportDialog()),
        new("Paste", "Paste Images", "Ctrl+V", async () => await Paste()),
        new("Undo", "Undo", "Ctrl+Z", () => RestoreHistory(false)),
        new("Redo", "Redo", "Ctrl+Y", () => RestoreHistory(true)),
        new("SelectAll", "Select All", "Ctrl+A", () => canvas.SetSelection(Board.References.Select(r => r.Id))),
        new("Group", "Group", "Ctrl+G", Group),
        new("Ungroup", "Ungroup", "Ctrl+Shift+G", Ungroup),
        new("Duplicate", "Duplicate", "Ctrl+D", Duplicate),
        new("Delete", "Delete Selection", "Delete", DeleteSelected)
    ];

    IntPtr handle;
    HwndSource? hwnd;
    readonly Dictionary<int, Shortcut> global = [];
    const int ExtendedStyle = -20;
    const long ExLayered = 0x80000, ExTransparent = 0x20, ExNoActivate = 0x08000000;
    const uint SWP_NOACTIVATE = 0x0010, SWP_NOZORDER = 0x0004;
    const uint MonitorDefault = 2;
    const int HotkeyMessage = 0x0312;
    Native.Rect fullscreenRect;
    double minimumWidth, minimumHeight;
    bool originalBorders;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        handle = new WindowInteropHelper(this).Handle;
        hwnd = HwndSource.FromHwnd(handle);
        hwnd?.AddHook(WindowMessages);
        UpdateTopmost();
        RestorePlacement();
        ApplyWindowStyle();
        RegisterKeys();
        Deactivated += (_, _) => EndCompare();
    }

    void RestorePlacement()
    {
        if (prefs.Placement is not { Length: 4 } p || p[2] - p[0] < 380 || p[3] - p[1] < 220) return;
        var rect = new Native.Rect { Left = p[0], Top = p[1], Right = p[2], Bottom = p[3] };
        if (Native.MonitorFromRect(ref rect, 0) == IntPtr.Zero) return;
        var placement = Native.Placement.Create();
        if (Native.GetWindowPlacement(handle, ref placement))
        {
            placement.Normal = rect;
            placement.Show = 1;
            Native.SetWindowPlacement(handle, ref placement);
        }
    }

    void SavePreferences()
    {
        var placement = Native.Placement.Create();
        if (handle != IntPtr.Zero && !fullscreen && Native.GetWindowPlacement(handle, ref placement))
        {
            var r = placement.Normal;
            prefs.Placement = [r.Left, r.Top, r.Right, r.Bottom];
            prefs.RestoreMaximized = WindowState == WindowState.Maximized;
        }
        if (fullscreen)
        {
            var r = fullscreenRect;
            prefs.Placement = [r.Left, r.Top, r.Right, r.Bottom];
            prefs.RestoreMaximized = maximizedBeforeFullscreen;
            prefs.Borders = originalBorders;
        }
        prefs.PickerHistory = [.. pickedColors];
        StorePrefs();
    }

    bool StorePrefs()
    {
        try
        {
            prefs.Seal();
            Storage.Atomic(settingsPath, stream => JsonSerializer.Serialize(stream, prefs, Board.JsonOptions));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Tell("Couldn’t save preferences · " + ex.Message);
            return false;
        }
    }

    void WindowMenu(object sender, RoutedEventArgs e)
    {
        SetMenu((Button)sender,
            Entry("Painting Mode", TogglePainting, GestureLabel("Painting"), tick: painting),
            new Separator(),
            Entry("Always on Top", ToggleTopmost, GestureLabel("Topmost"), tick: prefs.Topmost),
            Entry("Click-through", ToggleClickThrough, GestureLabel("ClickThrough"), tick: clickThrough),
            Entry("Compact", ToggleCompact, tick: compact),
            Entry("Borderless", () => { if (fullscreen) return; prefs.Borders = !prefs.Borders; ApplyWindowStyle(); StorePrefs(); }, tick: !prefs.Borders),
            Entry("References Only", ToggleInterface, GestureLabel("Interface"), tick: hidden),
            Entry("Fullscreen", ToggleFullscreen, GestureLabel("Fullscreen"), tick: fullscreen),
            Entry("Opacity…", OpacityDialog), BackgroundMenu(), new Separator(), Entry("Shortcuts…", ShortcutDialog));
    }

    MenuItem BackgroundMenu()
    {
        var menu = new MenuItem { Header = "Board Background" };
        SetMenuEntries(menu, CanvasBackgrounds.Select(background =>
            (Control)Entry(background.Value.Label, () => SetCanvasBackground(background.Key),
                tick: prefs.CanvasBackground == background.Key)).ToArray());
        return menu;
    }

    bool painting;
    bool compactBeforePainting;

    void UpdateTopmost() => Topmost = prefs.Topmost || painting || clickThrough;

    void ToggleTopmost()
    {
        prefs.Topmost = !prefs.Topmost;
        UpdateTopmost();
        if (!StorePrefs()) return;
        Tell(prefs.Topmost ? "Always on Top enabled." :
            Topmost ? "Always on Top will turn off when you exit the current mode." :
            "Always on Top disabled.");
    }

    void PaintingClicked(object sender, RoutedEventArgs e) => TogglePainting();

    /// <summary>One switch for painting next to Photoshop: always on top and compact, restored on exit.</summary>
    void TogglePainting()
    {
        if (fullscreen) return;
        if (!painting)
        {
            compactBeforePainting = compact;
            painting = true;
            UpdateTopmost();
            if (!compact) ToggleCompact();
            Tell($"Painting Mode · press {GestureLabel("Painting")} or click Painting to exit.");
        }
        else
        {
            painting = false;
            if (compact && !compactBeforePainting) ToggleCompact();
            UpdateTopmost();
            Tell("Painting Mode off.");
        }
        UpdateUi();
    }

    void ToggleClickThrough()
    {
        if (!clickThrough && !global.Values.Any(k => k.Id == "ClickThrough"))
        {
            Tell("Assign an available shortcut to restore controls before turning on click-through.");
            return;
        }
        clickThrough = !clickThrough;
        UpdateTopmost();
        ApplyWindowStyle();
        if (clickThrough) Tell("Click-through · " + GestureLabel("ClickThrough") + " to restore controls.");
    }

    void ToggleCompact()
    {
        compact = !compact;
        if (!compact && painting)
        {
            painting = false;
            UpdateTopmost();
        }
        if (compact && !fullscreen && WindowState == WindowState.Normal)
        {
            previousWindow = new Rect(Left, Top, Width, Height);
            Width = Math.Min(Width, 740);
            Height = Math.Min(Height, 470);
        }
        else if (!compact && !previousWindow.IsEmpty && previousWindow.Width >= MinWidth)
        {
            (Left, Top, Width, Height) = (previousWindow.Left, previousWindow.Top, previousWindow.Width, previousWindow.Height);
        }
        UpdateUi();
        if (compact) Tell("Compact mode.");
    }

    void ToggleInterface()
    {
        hidden = !hidden;
        ApplyWindowStyle();
        canvas.Focus();
    }

    void ToggleFullscreen()
    {
        if (!fullscreen)
        {
            var placement = Native.Placement.Create();
            if (!Native.GetWindowPlacement(handle, ref placement)) return;
            fullscreenRect = placement.Normal;
            maximizedBeforeFullscreen = WindowState == WindowState.Maximized;
            var info = Native.MonitorInfo.Create();
            if (!Native.GetMonitorInfo(Native.MonitorFromWindow(handle, MonitorDefault), ref info)) return;
            oldHidden = hidden;
            originalBorders = prefs.Borders;
            minimumWidth = MinWidth;
            minimumHeight = MinHeight;
            WindowState = WindowState.Normal;
            MinWidth = MinHeight = 0;
            fullscreen = hidden = true;
            prefs.Borders = false;
            ApplyWindowStyle();
            var r = info.Monitor;
            Native.SetWindowPos(handle, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, SWP_NOACTIVATE | SWP_NOZORDER);
        }
        else
        {
            fullscreen = false;
            hidden = oldHidden;
            prefs.Borders = originalBorders;
            MinWidth = minimumWidth;
            MinHeight = minimumHeight;
            ApplyWindowStyle();
            var placement = Native.Placement.Create();
            if (Native.GetWindowPlacement(handle, ref placement))
            {
                placement.Normal = fullscreenRect;
                placement.Show = maximizedBeforeFullscreen ? 3u : 1u;
                Native.SetWindowPlacement(handle, ref placement);
            }
        }
    }

    void ApplyWindowStyle()
    {
        if (handle == IntPtr.Zero) return;
        if (WindowChrome.GetWindowChrome(this) is { } chrome)
            chrome.ResizeBorderThickness = new Thickness(fullscreen ? 0 : prefs.Borders && !hidden ? 6 : 3);
        long style = Native.GetWindowLongPtr(handle, ExtendedStyle).ToInt64();
        if (prefs.Opacity < .999 || clickThrough)
        {
            style |= ExLayered;
            style = clickThrough ? style | ExTransparent | ExNoActivate : style & ~(ExTransparent | ExNoActivate);
            Native.SetWindowLongPtr(handle, ExtendedStyle, new IntPtr(style));
            Native.SetLayeredWindowAttributes(handle, 0, (byte)Math.Round(prefs.Opacity * 255), 2);
        }
        else Native.SetWindowLongPtr(handle, ExtendedStyle, new IntPtr(style & ~(ExLayered | ExTransparent | ExNoActivate)));
        Native.RedrawWindow(handle, IntPtr.Zero, IntPtr.Zero, 0x0185);
        UpdateUi();
    }

    void OpacityDialog()
    {
        var dialog = MakeDialog("Window Opacity", 375, 175);
        var box = new StackPanel { Margin = new Thickness(18) };
        var value = new TextBlock { Text = prefs.Opacity.ToString("P0") };
        var slider = new Slider { Minimum = .2, Maximum = 1, Value = prefs.Opacity, Margin = new Thickness(0, 10, 0, 13),
            TickFrequency = .01, IsSnapToTickEnabled = true };
        slider.ValueChanged += (_, e) =>
        {
            prefs.Opacity = e.NewValue;
            value.Text = prefs.Opacity.ToString("P0");
            ApplyWindowStyle();
        };
        box.Children.Add(value);
        box.Children.Add(slider);
        box.Children.Add(Small("Close", dialog.Close));
        dialog.Content = box;
        dialog.ShowDialog();
        StorePrefs();
    }

    /// <summary>Toggles a study setting on every selected reference, following the state of the primary one.</summary>
    void EditAll(Func<Study, bool> decide, Action<Study, bool> apply)
    {
        if (canvas.Primary is not { } primary) return;
        bool on = decide(primary.Study);
        Change(() => { foreach (var r in Selected()) apply(r.Study, on); });
    }

    void FlipSelection()
    {
        if (canvas.Selection.Count == 0) return;
        Change(() =>
        {
            foreach (var item in Selected()) item.Study.FlipX = !item.Study.FlipX;
        });
    }

    void RotateSelection(bool reset)
    {
        var items = Selected().Where(item => !reset || item.Angle != 0).ToArray();
        if (items.Length == 0) return;
        Change(() =>
        {
            foreach (var item in items)
                item.Angle = reset ? 0 : (item.Angle + 450) % 360;
        });
    }

    void UpgradeShortcuts()
    {
        var saved = prefs.Shortcuts;
        if (prefs.ShortcutDefaultsVersion < 2)
        {
            if (Gesture(saved.GetValueOrDefault("SampleGlobal", "")) ==
                new Binding(Key.F9, ModifierKeys.Control | ModifierKeys.Alt))
                saved.Remove("SampleGlobal");
            prefs.ShortcutDefaultsVersion = 2;
        }
        if (!saved.ContainsKey("Rotate"))
        {
            if (Gesture(saved.GetValueOrDefault("Flip", "")) == new Binding(Key.H, ModifierKeys.None) &&
                !saved.Values.Any(value => Gesture(value) == new Binding(Key.R, ModifierKeys.Shift)))
                saved.Remove("Flip");
            if (saved.Values.Any(value => Gesture(value) == new Binding(Key.R, ModifierKeys.None)))
                saved["Rotate"] = "";
        }
        // Commands added in 1.1 get their default only if no saved shortcut already uses that combination.
        if (saved.Count == 0) return;
        foreach (Shortcut key in Keys.Where(k => !saved.ContainsKey(k.Id)).ToArray())
            if (Gesture(key.Default) is { } fresh && saved.Values.Any(value => Gesture(value) == fresh))
                saved[key.Id] = "";
    }

    string GestureLabel(string id)
    {
        Shortcut key = Keys.First(x => x.Id == id);
        return prefs.Shortcuts.GetValueOrDefault(id, key.Default);
    }

    sealed record Binding(Key Key, ModifierKeys Modifiers);
    static readonly Binding StandaloneAlt = new(Key.LeftAlt, ModifierKeys.None);

    static Binding? Gesture(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (string.Equals(value.Trim(), "Alt", StringComparison.OrdinalIgnoreCase)) return StandaloneAlt;
        try
        {
            int separator = value.LastIndexOf('+');
            var modifiers = separator < 0 ? ModifierKeys.None :
                (ModifierKeys)new ModifierKeysConverter().ConvertFromInvariantString(value[..separator].Trim())!;
            var key = (Key)new KeyConverter().ConvertFromInvariantString(value[(separator + 1)..].Trim())!;
            return key is not (Key.None or Key.System or Key.LeftCtrl or Key.RightCtrl or
                Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
                ? new Binding(key, modifiers) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or FormatException) { return null; }
    }

    void RegisterKeys(bool reportErrors = true)
    {
        UnregisterKeys();
        int id = 1;
        foreach (Shortcut key in Keys.Where(k => k.Global))
        {
            int hotkeyId = id++;
            var gesture = Gesture(GestureLabel(key.Id));
            if (key.Id == "SampleGlobal" && gesture == StandaloneAlt)
            {
                RegisterAltInput(reportErrors);
                continue;
            }
            if (gesture == null || gesture.Modifiers == ModifierKeys.None) continue;
            bool registered = Native.RegisterHotKey(handle, hotkeyId, (uint)gesture.Modifiers | 0x4000u,
                (uint)KeyInterop.VirtualKeyFromKey(gesture.Key));
            if (registered) global.Add(hotkeyId, key);
            else if (reportErrors) Tell("Global shortcut unavailable · " + GestureLabel(key.Id));
        }
    }

    void UnregisterKeys()
    {
        UnregisterAltInput();
        foreach (int id in global.Keys) Native.UnregisterHotKey(handle, id);
        global.Clear();
    }

    bool IsShortcutRegistered(string id) => (id == "SampleGlobal" && altInputRegistered) ||
        global.Values.Any(item => item.Id == id);

    static Key EventKey(KeyEventArgs e) => e.Key switch
    {
        Key.System => e.SystemKey,
        Key.ImeProcessed => e.ImeProcessedKey,
        Key.DeadCharProcessed => e.DeadCharProcessedKey,
        _ => e.Key
    };

    IntPtr WindowMessages(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == InputMessage && altInputRegistered) HandleAltInput(lParam);
        if (message == HotkeyMessage && global.TryGetValue(wParam.ToInt32(), out var key))
        {
            handled = true;
            Dispatcher.BeginInvoke(key.Run);
        }
        return IntPtr.Zero;
    }

    void LocalKeys(object sender, KeyEventArgs e)
    {
        if (e.IsRepeat || e.OriginalSource is TextBoxBase || e.OriginalSource is PasswordBox || e.OriginalSource is ComboBox) return;
        var key = EventKey(e);
        if (key == Key.Tab && !canvas.IsKeyboardFocusWithin && !hidden) return;
        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (fullscreen) ToggleFullscreen();
            else if (picker) TogglePicker();
            else if (hidden) ToggleInterface();
            else if (Gesture(GestureLabel("ResetRotation")) == new Binding(Key.Escape, ModifierKeys.None))
                RotateSelection(true);
            else canvas.SetSelection([]);
            e.Handled = true;
            return;
        }
        foreach (var item in Keys.Where(k => !k.Global))
        {
            var gesture = Gesture(GestureLabel(item.Id));
            if (gesture?.Key != key || gesture.Modifiers != Keyboard.Modifiers) continue;
            e.Handled = true;
            if (item.Id == "Original") BeginCompare(key);
            else item.Run();
            return;
        }
    }

    Key? compareKey;
    long compareSince;

    // A short tap latches the comparison; holding the key shows the original only while it is down.
    void BeginCompare(Key key)
    {
        if (showOriginal)
        {
            compareKey = null;
            SetOriginal(false, true);
            return;
        }
        compareKey = key;
        compareSince = Environment.TickCount64;
        SetOriginal(true, false);
    }

    void LocalKeysUp(object sender, KeyEventArgs e)
    {
        if (compareKey is not { } key || EventKey(e) != key) return;
        EndCompare();
    }

    void EndCompare()
    {
        if (compareKey == null) return;
        compareKey = null;
        if (Environment.TickCount64 - compareSince > 350) SetOriginal(false, false);
        else Tell($"Compare locked · press {GestureLabel("Original")} again to return to the adjusted image.");
    }

    async void SampleGlobal()
    {
        if (TryGetSamplePoint(out Point point)) await Pick(point);
    }

    bool TryGetSamplePoint(out Point point)
    {
        point = default;
        if (WindowState == WindowState.Minimized || syncDetails != null || !Native.GetCursorPos(out var p)) return false;
        if (!clickThrough && Native.GetAncestor(Native.WindowFromPoint(p), 2) != handle) return false;
        point = canvas.PointFromScreen(new Point(p.X, p.Y));
        return point.X >= 0 && point.Y >= 0 && point.X < canvas.ActualWidth && point.Y < canvas.ActualHeight;
    }

    Window MakeDialog(string title, double width, double height, bool closeOnEscape = true)
    {
        var dialog = new Window { Owner = this, Title = title, Width = width, Height = height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Background = StudioTheme.Brush("PanelBrush"), Foreground = StudioTheme.Brush("TextBrush"),
            FontFamily = FontFamily, FontSize = FontSize };
        if (closeOnEscape) dialog.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
        return dialog;
    }

    // Inside the data folder: %LOCALAPPDATA%\ArtistReferenceStudio for the installed app (the same path as before),
    // Data next to the EXE for the portable one, so the portable app writes nothing outside its own folder.
    string SyncFilePath => Path.Combine(dataFolder, "PhotoshopSync", "Color.json");
    FileColorBridge? fileBridge;
    TextBlock? syncDetails;
    string? networkIssue, fileIssue;

    void UpdateSyncButton()
    {
        bool networkConnected = bridge?.Connected == true;
        bool waiting = prefs.SyncEnabled && !networkConnected && fileBridge == null;
        SyncLabel.Text = networkConnected ? "Photoshop · connected" :
            fileBridge != null ? "Photoshop · file ready" : waiting ? "Photoshop · waiting" : "Photoshop Sync";
        SyncIndicator.Fill = StudioTheme.Brush(networkConnected || fileBridge != null ? "AccentBrush" : waiting ? "ActiveLineBrush" : "LineBrush");
        SyncButton.ToolTip = networkConnected || fileBridge != null ? "Photoshop Sync connected · click for details" :
            waiting ? "Waiting for the Photoshop panel · click for instructions" : "Connect Photoshop · click to set up";
        SetActive(SyncButton, networkConnected || fileBridge != null);
        if (syncDetails == null) return;
        string network = !prefs.SyncEnabled ? "Local communication is off. Enable it in step 1 to pair with a code." :
            networkConnected ? $"Code connection active · localhost:{bridge!.LocalPort}." :
            bridge?.Rejected == true ? "The panel sent a different code. Copy the code above and try pairing again in the panel." :
            bridge?.Blocked == true ? "A request from a web page or another host name was refused. If the Photoshop panel can’t connect while this message is shown, use Connect via File." :
            networkIssue ?? (bridge != null ? $"Waiting for the Photoshop panel on localhost:{bridge.LocalPort}. Use panel version 1.1.1 or later." :
                "Waiting for the panel to pair with a code.");
        string file = fileBridge != null ? "File ready. Confirm the connection in the Photoshop panel." :
            fileIssue ?? "File connection hasn’t been set up.";
        string shortcut = IsShortcutRegistered("SampleGlobal")
            ? $"Sample under cursor · {GestureLabel("SampleGlobal")}"
            : "The sampling shortcut is unassigned or unavailable. Change it in Window → Shortcuts.";
        syncDetails.Text = $"{network}\n{file}\n{shortcut}";
    }

    void StartSync()
    {
        StartNetworkSync();
        if (prefs.SyncFileEnabled) PrepareSyncFile();
        UpdateSyncButton();
    }

    void StartNetworkSync()
    {
        try { bridge ??= new SyncBridge(prefs.Token); networkIssue = null; }
        catch (System.Net.Sockets.SocketException ex)
        {
            networkIssue = $"Code connection unavailable. Ports {string.Join(", ", SyncBridge.Ports)} are in use or reserved by Windows " +
                $"({ex.Message}). Connect via file instead.";
        }
    }

    void PrepareSyncFile()
    {
        try { fileBridge ??= new FileColorBridge(SyncFilePath); fileIssue = null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            fileIssue = "File unavailable · " + ex.Message;
        }
    }

    void StopSync()
    {
        bridge?.Dispose();
        bridge = null;
        try { fileBridge?.Close(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            fileIssue = "Couldn’t update file · " + ex.Message;
        }
        fileBridge = null;
    }

    bool PublishSync(Rgb color)
    {
        bridge?.Publish(color);
        try { fileBridge?.Publish(color); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Tell("Couldn’t send color via file · " + ex.Message);
            return bridge?.Connected == true;
        }
        return bridge?.Connected == true || fileBridge != null;
    }

    void SendSyncTest(TextBlock result)
    {
        var probe = new Rgb(223, 31, 150);
        result.Text = PublishSync(probe)
            ? $"Test color {probe.Hex} sent. Check the Photoshop panel."
            : "Pair with a code or set up a file connection first.";
    }

    void SyncClicked(object sender, RoutedEventArgs e)
    {
        var dialog = MakeDialog("Photoshop Sync", 560, 600);
        var box = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
        AddHeading(box, "Photoshop Sync");
        box.Children.Add(new TextBlock { Text = "Use the Artist Reference Studio panel in Photoshop to set the foreground color from your samples. Open it from Plugins → Artist Reference Studio.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4), Foreground = StudioTheme.Brush("MutedBrush") });

        StackPanel Step(int number, string title)
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 6) };
            header.Children.Add(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = StudioTheme.Brush("ActiveBrush"),
                Margin = new Thickness(0, 0, 9, 0), Child = new TextBlock { Text = number.ToString(CultureInfo.InvariantCulture), FontSize = 12,
                    FontWeight = FontWeights.SemiBold, Foreground = StudioTheme.Brush("AccentTextBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
            header.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            box.Children.Add(header);
            var body = new StackPanel { Margin = new Thickness(31, 0, 0, 0) };
            box.Children.Add(body);
            return body;
        }
        TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Margin = new Thickness(0, 2, 0, 7),
            Foreground = StudioTheme.Brush("MutedBrush") };

        var method = Step(1, "Choose a Connection");
        var codePanel = new StackPanel { Margin = new Thickness(0, 9, 0, 0) };
        var filePanel = new StackPanel { Margin = new Thickness(0, 9, 0, 0) };
        void ShowMethod(bool file)
        {
            codePanel.Visibility = file ? Visibility.Collapsed : Visibility.Visible;
            filePanel.Visibility = file ? Visibility.Visible : Visibility.Collapsed;
        }
        method.Children.Add(Segmented(["Code · recommended", "Local File"], prefs.SyncFileEnabled && fileBridge != null ? 1 : 0,
            choice => ShowMethod(choice == 1)));
        method.Children.Add(codePanel);
        method.Children.Add(filePanel);

        var enabled = new CheckBox { Content = "Enable local communication (this computer only)", IsChecked = prefs.SyncEnabled };
        codePanel.Children.Add(enabled);
        codePanel.Children.Add(Note("Paste this pairing code into the Photoshop panel and connect."));
        var code = new TextBox { Text = prefs.Token, IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            Margin = new Thickness(0, 0, 0, 7), Height = 28 };
        AutomationProperties.SetName(code, "Pairing Code");
        codePanel.Children.Add(code);
        var buttons = new WrapPanel();
        buttons.Children.Add(Small("Copy Code", () => Copy(prefs.Token)));
        var regenerate = Small("Regenerate", () =>
        {
            bridge?.Dispose();
            bridge = null;
            prefs.Token = PairingCode.New();
            code.Text = prefs.Token;
            if (prefs.SyncEnabled) StartNetworkSync();
            StorePrefs();
            UpdateSyncButton();
        });
        regenerate.ToolTip = "Create a new code. You’ll need to pair the Photoshop panel again.";
        buttons.Children.Add(regenerate);
        codePanel.Children.Add(buttons);
        enabled.Click += (_, _) =>
        {
            prefs.SyncEnabled = enabled.IsChecked == true;
            if (prefs.SyncEnabled) StartSync();
            else StopSync();
            StorePrefs();
            UpdateSyncButton();
        };

        filePanel.Children.Add(Note("If local communication is blocked, prepare a file here. In the Photoshop panel, choose the file connection and paste the path into the file picker."));
        filePanel.Children.Add(Small("Prepare File and Copy Path", () =>
        {
            prefs.SyncEnabled = prefs.SyncFileEnabled = true;
            enabled.IsChecked = true;
            StartSync();
            StorePrefs();
            if (fileBridge != null) Copy(SyncFilePath);
        }));
        ShowMethod(prefs.SyncFileEnabled && fileBridge != null);

        var test = Step(2, "Test the Connection");
        test.Children.Add(Note("The Photoshop panel should show #DF1F96 after you send the test color."));
        var result = new TextBlock { Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        test.Children.Add(Small("Send Test Color", () => SendSyncTest(result)));
        test.Children.Add(result);

        var use = Step(3, "Status and Sampling");
        syncDetails = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 21 };
        use.Children.Add(syncDetails);
        use.Children.Add(Note("Turn on Painting Mode to keep the board above Photoshop."));

        var close = Small("Close", dialog.Close);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 18, 0, 0);
        box.Children.Add(close);
        UpdateSyncButton();
        dialog.Content = new ScrollViewer { Content = box, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        try { dialog.ShowDialog(); }
        finally { syncDetails = null; }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct Pt { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct MonitorInfo
        {
            public uint Size;
            public Rect Monitor, Work;
            public uint Flags;
            public static MonitorInfo Create() => new() { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        }
        [StructLayout(LayoutKind.Sequential)] public struct Placement
        {
            public uint Length, Flags, Show;
            public Pt Min, Max;
            public Rect Normal;
            public static Placement Create() => new() { Length = (uint)Marshal.SizeOf<Placement>() };
        }
        [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);
        [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
        [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32")] public static extern bool GetCursorPos(out Pt point);
        [DllImport("user32")] public static extern IntPtr WindowFromPoint(Pt point);
        [DllImport("user32")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32")] public static extern IntPtr MonitorFromRect(ref Rect rect, uint flags);
        [DllImport("user32", EntryPoint = "GetMonitorInfoW")] public static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32")] public static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("user32")] public static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("user32")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr previous, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32")] public static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, uint flags);
    }
}
