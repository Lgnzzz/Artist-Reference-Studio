using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Ars.Core;
using Microsoft.Win32;

namespace Ars;

public partial class MainWindow
{
    readonly TextBlock analysisInfo = new() { Foreground = StudioTheme.Brush("MutedBrush"), FontSize = 11, Margin = new Thickness(0, 5, 0, 4),
        TextWrapping = TextWrapping.Wrap };
    readonly Histogram histogram = new() { Height = 63, Margin = new Thickness(0, 5, 0, 9) };
    readonly WrapPanel dominant = new() { Margin = new Thickness(0, 5, 0, 7) };
    DispatcherTimer? analysisTimer;
    (Raster? Raster, Crop Crop) lastAnalysis;
    bool analysisRunning;
    readonly List<(Button Button, StudyPreset Preset)> presetButtons = [];
    readonly List<(Button Button, int Columns, int Rows)> gridButtons = [];

    sealed record StudyPreset(string Name, string Tip, Func<Study, Study> Apply);

    // Each preset only touches the "Value and Detail" group, so color and composition are preserved.
    static readonly StudyPreset[] Presets =
    [
        new("Values", "View luminance to study tonal values.", s => s with { Gray = true }),
        new("Notan 2", "Two masses: light and shadow.", s => s with { Gray = true, Posterize = 2, Detail = .35 }),
        new("Notan 3", "Three masses: light, midtone, and shadow.", s => s with { Gray = true, Posterize = 3, Detail = .25 }),
        new("Masses", "Group values and reduce detail while preserving color.", s => s with { Tonal = .65, Detail = .45 }),
        new("Squint", "Blur and simplify as if squinting.", s => s with { Squint = true })
    ];

    static Study ClearValues(Study s) => s with { Gray = false, Squint = false, Posterize = 0, Tonal = 0, Chroma = 0, Detail = 0, Blur = 0 };
    static Study ClearLight(Study s) => s with { Exposure = 0, Contrast = 0, Saturation = 0, Temperature = 0 };
    static Study ClearGrid(Study s) => s with { GridColumns = 0, GridRows = 0, GridOpacity = .40, GridDark = false };
    static bool IsPreset(Study s, StudyPreset preset) => preset.Apply(ClearValues(s)) == s;

    void BuildStudy()
    {
        foreach (FrameworkElement shared in new FrameworkElement[] { analysisInfo, histogram, dominant })
            (shared.Parent as Panel)?.Children.Remove(shared);
        StudyBody.Children.Clear();
        presetButtons.Clear();
        gridButtons.Clear();
        if (canvas.Primary is not { } r)
        {
            AddHeading(StudyBody, "Adjustments");
            StudyBody.Children.Add(new TextBlock { Text = "Select a reference to study its values, colors, and structure.",
                Foreground = StudioTheme.Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 8) });
            return;
        }
        Reference[] targets = Selected().ToArray();
        void Each(Action<Reference> apply) { foreach (var item in targets) apply(item); }

        if (targets.Length > 1)
        {
            AddHeading(StudyBody, $"{targets.Length} references selected");
            StudyBody.Children.Add(new TextBlock { Text = "Adjustments apply to all selected references. Values and analysis show " + r.Name,
                FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = StudioTheme.Brush("AccentTextBrush"), Margin = new Thickness(0, 3, 0, 0) });
        }
        else
        {
            var title = AddHeading(StudyBody, r.Name);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.ToolTip = r.Name;
        }
        StudyBody.Children.Add(analysisInfo);

        StudyBody.Children.Add(new TextBlock { Text = "Quick Studies", FontSize = 12, FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.Brush("MutedBrush"), Margin = new Thickness(0, 8, 0, 5) });
        var quick = new WrapPanel();
        foreach (var preset in Presets)
        {
            var button = Compact(preset.Name, () =>
            {
                bool active = IsPreset(r.Study, preset);
                Change(() => Each(x => x.Study = active ? ClearValues(x.Study) : preset.Apply(ClearValues(x.Study))));
            });
            button.ToolTip = preset.Tip + " Click again to turn off.";
            presetButtons.Add((button, preset));
            quick.Children.Add(button);
        }
        StudyBody.Children.Add(quick);

        var values = Collapsible("values", "Value and Detail", () => Each(x => x.Study = ClearValues(x.Study)));
        var toggles = new WrapPanel { Margin = new Thickness(0, 2, 0, 7) };
        toggles.Children.Add(StudyToggle("Grayscale", r.Study.Gray, on => Each(x => x.Study.Gray = on),
            "Show luminance only."));
        toggles.Children.Add(StudyToggle("Squint Mode", r.Study.Squint, on => Each(x => x.Study.Squint = on),
            "Blur and simplify as if squinting to see the main masses."));
        values.Children.Add(toggles);
        SliderRow(values, "Levels", r.Study.Posterize, 0, 16, 1,
            v => Each(x => x.Study.Posterize = (int)Math.Round(v) is 1 ? 2 : (int)Math.Round(v)),
            "Posterization. Choose 2–16 levels, or 0 to turn it off.");
        SliderRow(values, "Tonal Masses", r.Study.Tonal, 0, 1, .01, v => Each(x => x.Study.Tonal = v),
            "Simplify values into shadows, midtones, and highlights.");
        SliderRow(values, "Simplify Color", r.Study.Chroma, 0, 1, .01, v => Each(x => x.Study.Chroma = v));
        SliderRow(values, "Reduce Detail", r.Study.Detail, 0, 1, .01, v => Each(x => x.Study.Detail = v),
            "Smooth surfaces while preserving major edges.");
        SliderRow(values, "Blur", r.Study.Blur, 0, 40, .25, v => Each(x => x.Study.Blur = v));

        var light = Collapsible("light", "Color and Light", () => Each(x => x.Study = ClearLight(x.Study)));
        SliderRow(light, "Exposure EV", r.Study.Exposure, -4, 4, .05, v => Each(x => x.Study.Exposure = v));
        SliderRow(light, "Contrast", r.Study.Contrast, -1, 1, .01, v => Each(x => x.Study.Contrast = v));
        SliderRow(light, "Saturation", r.Study.Saturation, -1, 1, .01, v => Each(x => x.Study.Saturation = v));
        SliderRow(light, "Temperature", r.Study.Temperature, -1, 1, .01, v => Each(x => x.Study.Temperature = v));

        var composition = Collapsible("composition", "Composition", () => Each(x =>
        {
            x.Study = x.Study with { FlipX = false, FlipY = false };
            x.Angle = 0;
        }));
        var flips = new WrapPanel { Margin = new Thickness(0, 2, 0, 5) };
        flips.Children.Add(StudyToggle("Flip Horizontal", r.Study.FlipX, on => Each(x => x.Study.FlipX = on)));
        flips.Children.Add(StudyToggle("Flip Vertical", r.Study.FlipY, on => Each(x => x.Study.FlipY = on)));
        composition.Children.Add(flips);
        SliderRow(composition, "Rotation °", r.Angle, -360, 360, .5, v => Each(x => x.Angle = v));

        var grid = Collapsible("grid", "Grid", () => Each(x => x.Study = ClearGrid(x.Study)));
        var gridPresets = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
        foreach (var (label, columns, rows) in new[] { ("None", 0, 0), ("2 × 2", 2, 2), ("Thirds", 3, 3), ("4 × 4", 4, 4) })
        {
            var button = Compact(label, () => Change(() => Each(x => x.Study = x.Study with { GridColumns = columns, GridRows = rows })));
            gridButtons.Add((button, columns, rows));
            gridPresets.Children.Add(button);
        }
        grid.Children.Add(gridPresets);
        SliderRow(grid, "Columns", r.Study.GridColumns, 0, 24, 1, v => Each(x => x.Study.GridColumns = (int)Math.Round(v)));
        SliderRow(grid, "Rows", r.Study.GridRows, 0, 24, 1, v => Each(x => x.Study.GridRows = (int)Math.Round(v)));
        SliderRow(grid, "Opacity", r.Study.GridOpacity, 0, 1, .01, v => Each(x => x.Study.GridOpacity = v));
        grid.Children.Add(LabeledRow("Lines", Segmented(["Light", "Dark"], r.Study.GridDark ? 1 : 0,
            choice => Change(() => Each(x => x.Study.GridDark = choice == 1), false))));

        var crop = Collapsible("crop", "Crop", () => Each(x => CropTo(x, default)), open: false);
        var c = r.Crop;
        SliderRow(crop, "Left %", c.Left * 100, 0, 98, 1,
            v => Each(x => CropTo(x, x.Crop with { Left = Math.Min(v / 100, .979 - x.Crop.Right) })));
        SliderRow(crop, "Top %", c.Top * 100, 0, 98, 1,
            v => Each(x => CropTo(x, x.Crop with { Top = Math.Min(v / 100, .979 - x.Crop.Bottom) })));
        SliderRow(crop, "Right %", c.Right * 100, 0, 98, 1,
            v => Each(x => CropTo(x, x.Crop with { Right = Math.Min(v / 100, .979 - x.Crop.Left) })));
        SliderRow(crop, "Bottom %", c.Bottom * 100, 0, 98, 1,
            v => Each(x => CropTo(x, x.Crop with { Bottom = Math.Min(v / 100, .979 - x.Crop.Top) })));

        var analysis = Collapsible("analysis", "Analysis", null);
        analysis.Children.Add(Caption("Value Histogram"));
        analysis.Children.Add(histogram);
        analysis.Children.Add(Caption("Dominant colors · click to sample"));
        analysis.Children.Add(dominant);

        var reset = Small(targets.Length > 1 ? "Reset All Adjustments" : "Reset Adjustments",
            () => Change(() => Each(x => x.Study = new Study())));
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        reset.Margin = new Thickness(0, 12, 0, 0);
        StudyBody.Children.Add(reset);
        RefreshStudyState();
    }

    /// <summary>Highlights the quick studies and grid presets that match the primary reference.</summary>
    void RefreshStudyState()
    {
        if (canvas.Primary is not { } r) return;
        foreach (var (button, preset) in presetButtons) SetActive(button, IsPreset(r.Study, preset));
        foreach (var (button, columns, rows) in gridButtons)
            SetActive(button, r.Study.GridColumns == columns && r.Study.GridRows == rows);
    }

    StackPanel Collapsible(string id, string title, Action? reset, bool open = true)
    {
        bool expanded = prefs.Sections.TryGetValue(id, out bool saved) ? saved : open;
        StudyBody.Children.Add(new Border { Height = 1, Background = StudioTheme.Brush("DividerBrush"), Margin = new Thickness(0, 11, 0, 3) });
        var header = new DockPanel();
        var body = new StackPanel { Margin = new Thickness(0, 2, 0, 3), Visibility = expanded ? Visibility.Visible : Visibility.Collapsed };
        var chevron = new Path { Style = (Style)FindResource("ToolIcon"), Width = 8, Height = 8, Margin = new Thickness(2, 0, 9, 0) };
        void Show()
        {
            body.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            chevron.Data = Geometry.Parse(expanded ? "M1,3 L5,7 9,3" : "M3,1 L7,5 3,9");
        }
        if (reset != null)
        {
            var link = new Button { Content = "Reset", Style = (Style)FindResource("LinkButton"), ToolTip = "Reset " + title.ToLowerInvariant() };
            AutomationProperties.SetName(link, "Reset " + title);
            link.Click += (_, _) => Change(reset);
            DockPanel.SetDock(link, Dock.Right);
            header.Children.Add(link);
        }
        var label = new StackPanel { Orientation = Orientation.Horizontal };
        label.Children.Add(chevron);
        label.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
        var toggle = new Button { Content = label, Style = (Style)FindResource("SectionHeader") };
        AutomationProperties.SetName(toggle, title);
        toggle.Click += (_, _) =>
        {
            expanded = !expanded;
            prefs.Sections[id] = expanded;
            Show();
        };
        header.Children.Add(toggle);
        Show();
        StudyBody.Children.Add(header);
        StudyBody.Children.Add(body);
        return body;
    }

    static TextBlock Caption(string text) => new()
    {
        Text = text, FontSize = 11, Foreground = StudioTheme.Brush("MutedBrush"), Margin = new Thickness(0, 4, 0, 0)
    };

    Button Compact(string text, Action action)
    {
        var button = Small(text, action);
        button.MinHeight = 27;
        button.Padding = new Thickness(9, 2, 9, 2);
        button.Margin = new Thickness(0, 0, 5, 5);
        return button;
    }

    /// <summary>A segmented control: one active option at a time, styled like the inspector tabs.</summary>
    Border Segmented(string[] options, int selected, Action<int> choose, string? tooltip = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var buttons = new List<Button>();
        for (int i = 0; i < options.Length; i++)
        {
            int index = i;
            var button = new Button { Content = options[i], Style = (Style)FindResource("Quiet"), MinHeight = 25,
                Padding = new Thickness(11, 1, 11, 1), Margin = new Thickness(0, 0, i < options.Length - 1 ? 2 : 0, 0), FontSize = 12 };
            button.Click += (_, _) =>
            {
                for (int k = 0; k < buttons.Count; k++) SetActive(buttons[k], k == index);
                choose(index);
            };
            SetActive(button, i == selected);
            buttons.Add(button);
            row.Children.Add(button);
        }
        return new Border { Background = StudioTheme.Brush("ChromeBrush"), Padding = new Thickness(2), CornerRadius = new CornerRadius(7),
            HorizontalAlignment = HorizontalAlignment.Left, Child = row, ToolTip = tooltip };
    }

    static Grid LabeledRow(string text, UIElement content)
    {
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        return grid;
    }

    static void CropTo(Reference r, Crop requested)
    {
        var c = new Crop(Math.Max(0, requested.Left), Math.Max(0, requested.Top), Math.Max(0, requested.Right), Math.Max(0, requested.Bottom));
        r.Width = Math.Clamp(r.Width * c.Width / r.Crop.Width, 1, 1e7);
        r.Height = Math.Clamp(r.Height * c.Height / r.Crop.Height, 1, 1e7);
        r.Crop = c;
    }

    CheckBox StudyToggle(string text, bool enabled, Action<bool> apply, string? tooltip = null)
    {
        var toggle = new CheckBox { Content = text, IsChecked = enabled, Margin = new Thickness(0, 3, 15, 4), ToolTip = tooltip };
        toggle.Click += (_, _) => Change(() => apply(toggle.IsChecked == true), false);
        return toggle;
    }

    void SliderRow(Panel body, string text, double current, double min, double max, double step, Action<double> apply, string? tooltip = null)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2), ToolTip = tooltip };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(51) });
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
        var slider = new Slider { Minimum = min, Maximum = max, Value = current, TickFrequency = step, IsSnapToTickEnabled = true,
            SmallChange = step, LargeChange = step * 5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 7, 0),
            AutoToolTipPlacement = AutoToolTipPlacement.TopLeft, AutoToolTipPrecision = step < 1 ? 2 : 0 };
        var field = new TextBox { Text = Format(current), Height = 24, FontSize = 11.5, TextAlignment = TextAlignment.Right };
        AutomationProperties.SetName(slider, text);
        AutomationProperties.SetName(field, text);
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(field, 2);
        grid.Children.Add(label);
        grid.Children.Add(slider);
        grid.Children.Add(field);
        body.Children.Add(grid);

        string? transaction = null;
        slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => transaction = History.Capture(Board)));
        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
        {
            if (transaction != null) Commit(transaction);
            transaction = null;
        }));
        slider.ValueChanged += (_, e) =>
        {
            string? before = transaction == null ? History.Capture(Board) : null;
            apply(e.NewValue);
            field.Text = Format(e.NewValue);
            canvas.Refresh();
            if (before != null) Commit(before);
        };
        field.LostKeyboardFocus += (_, _) => Submit();
        field.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            Submit();
            canvas.Focus();
            e.Handled = true;
        };
        void Submit()
        {
            if (double.TryParse(field.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double number) ||
                double.TryParse(field.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                if (double.IsFinite(number)) slider.Value = Math.Clamp(Math.Round(number / step) * step, min, max);
            field.Text = Format(slider.Value);
        }
        static string Format(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);
    }

    static TextBlock AddHeading(Panel parent, string text)
    {
        var title = new TextBlock { Text = text, FontSize = 17, FontWeight = FontWeights.SemiBold };
        parent.Children.Add(title);
        return title;
    }

    static void Section(Panel pane, string title)
    {
        pane.Children.Add(new Border { Height = 1, Background = StudioTheme.Brush("DividerBrush"), Margin = new Thickness(0, 13, 0, 10) });
        pane.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.Brush("MutedBrush"), Margin = new Thickness(0, 0, 0, 6) });
    }

    void QueueAnalysis()
    {
        if (analysisTimer == null)
        {
            analysisTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(180) };
            analysisTimer.Tick += async (_, _) => await UpdateAnalysis();
        }
        analysisTimer.Start();
        if (picker) PreviewColor();
    }

    async Task UpdateAnalysis()
    {
        analysisTimer?.Stop();
        if (analysisRunning) { analysisTimer?.Start(); return; }
        if (!inspector || hidden || compact || colorMode || canvas.Primary is not { } r) return;
        if (canvas.Inspection(r, showOriginal) is not { } inspection)
        {
            analysisInfo.Text = canvas.ImageIssue(r) ?? "Preparing preview…";
            analysisInfo.ToolTip = analysisInfo.Text;
            histogram.Values = [];
            dominant.Children.Clear();
            lastAnalysis = default;
            return;
        }
        analysisInfo.Text = inspection.Info + (showOriginal ? " · original" : "");
        analysisInfo.ToolTip = analysisInfo.Text;
        var key = ((Raster?)inspection.Raster, r.Crop);
        if (key == lastAnalysis) return;
        analysisRunning = true;
        try
        {
            var result = await Task.Run(() => Pixels.Analyze(inspection.Raster, key.Item2));
            if (canvas.Primary != r || r.Crop != key.Item2) return;
            lastAnalysis = key;
            histogram.Values = result.Histogram;
            dominant.Children.Clear();
            foreach (Rgb value in result.Palette)
                dominant.Children.Add(Swatch(value, () => UseSwatch(value)));
        }
        finally { analysisRunning = false; }
    }

    sealed class Histogram : FrameworkElement
    {
        int[] values = [];
        public int[] Values { set { values = value; InvalidateVisual(); } }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(BoardCanvas.Fill("#1E1E1E"), null, new Rect(RenderSize));
            if (values.Length == 0 || values.Max() == 0) return;
            double max = values.Max(), width = ActualWidth / values.Length;
            var brush = BoardCanvas.Fill("#B6B6B6");
            for (int i = 0; i < values.Length; i++)
            {
                double h = (ActualHeight - 5) * Math.Sqrt(values[i] / max);
                dc.DrawRectangle(brush, null, new Rect(i * width, ActualHeight - h, Math.Max(1, width), h));
            }
        }
    }

    readonly Magnifier magnifier = new() { Height = 126, Margin = new Thickness(0, 6, 0, 7) };
    readonly TextBlock swatchValue = new() { FontFamily = new FontFamily("Consolas"), FontSize = 12,
        LineHeight = 20, Margin = new Thickness(0, 6, 0, 8) };
    readonly Border swatchBlock = new() { Height = 30, CornerRadius = new CornerRadius(5, 0, 0, 5),
        BorderThickness = new Thickness(1, 1, 0, 1), BorderBrush = StudioTheme.Brush("LineBrush") };
    readonly TextBlock valueLabel = new() { FontSize = 11.5, FontWeight = FontWeights.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly Border valueBlock = new() { Width = 78, Height = 30, CornerRadius = new CornerRadius(0, 5, 5, 0),
        BorderThickness = new Thickness(1), BorderBrush = StudioTheme.Brush("LineBrush"),
        ToolTip = "Gray with the same lightness (L*). Scale: 0 black, 10 white." };
    readonly ComboBox sizes = new() { Width = 95, HorizontalAlignment = HorizontalAlignment.Left,
        SelectedValuePath = nameof(ComboBoxItem.Tag) };
    readonly WrapPanel colorHistory = new(), palette = new();
    readonly ComboBox palettePicker = new() { MinWidth = 115, MaxWidth = 250, Margin = new Thickness(0, 5, 0, 6) };
    bool refreshingPalette;
    readonly List<Rgb> pickedColors = [];
    Rgb? lastColor;
    BoardCanvas.Sample? lastSample;

    /// <summary>The sample follows what is on screen, unless the user asks for the original pixels.</summary>
    bool SampleOriginal => prefs.SampleOriginal || showOriginal;

    void SetupColor()
    {
        AddHeading(ColorBody, "Color Sampling");
        foreach (int size in Preferences.SampleAreas)
            sizes.Items.Add(new ComboBoxItem { Content = size == 1 ? "Single Pixel" : $"{size} × {size} px", Tag = size });
        sizes.SelectedValue = prefs.SampleArea;
        sizes.SelectionChanged += (_, _) =>
        {
            if (sizes.SelectedItem is not ComboBoxItem { Tag: int size } || size == prefs.SampleArea) return;
            prefs.SampleArea = size;
            StorePrefs();
            PreviewColor();
        };
        sizes.ToolTip = "Average nearby pixels in linear light.";
        AutomationProperties.SetName(sizes, "Sample area");
        var options = new StackPanel { Margin = new Thickness(0, 8, 0, 2) };
        options.Children.Add(LabeledRow("Area", sizes));
        options.Children.Add(LabeledRow("Source", Segmented(["As Shown", "Original"], prefs.SampleOriginal ? 1 : 0, choice =>
        {
            prefs.SampleOriginal = choice == 1;
            PreviewColor();
        }, "As Shown follows adjustments and Compare mode. Original always samples the unfiltered, unflipped image.")));
        ColorBody.Children.Add(options);
        ColorBody.Children.Add(magnifier);
        valueBlock.Child = valueLabel;
        var swatches = new Grid();
        swatches.ColumnDefinitions.Add(new ColumnDefinition());
        swatches.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(valueBlock, 1);
        swatches.Children.Add(swatchBlock);
        swatches.Children.Add(valueBlock);
        ColorBody.Children.Add(swatches);
        ColorBody.Children.Add(swatchValue);
        var copy = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (string name in new[] { "HEX", "RGB", "HSV", "HSL" })
        {
            var button = Small(name, () => { if (lastColor is Rgb color) Copy(Representation(color, name)); });
            button.ToolTip = "Copy as " + name;
            copy.Children.Add(button);
        }
        ColorBody.Children.Add(copy);
        ColorBody.Children.Add(Small("Add to Palette", () =>
        {
            if (lastColor is not Rgb color || Board.Palette.Contains(color) || Board.Palette.Count >= 128) return;
            Change(() => Board.Palette.Add(color), false);
            PopulateSwatches();
        }));
        Section(ColorBody, "History");
        ColorBody.Children.Add(colorHistory);
        Section(ColorBody, "Board Palettes");
        ColorBody.Children.Add(palettePicker);
        palettePicker.SelectionChanged += (_, _) =>
        {
            if (refreshingPalette || palettePicker.SelectedIndex < 0) return;
            Change(() => Board.ActivePalette = palettePicker.SelectedIndex, false);
            PopulateSwatches();
        };
        var palettes = new WrapPanel { Margin = new Thickness(0, 2, 0, 7) };
        palettes.Children.Add(Small("New", () => RenamePalette(true)));
        palettes.Children.Add(Small("Rename", () => RenamePalette(false)));
        palettes.Children.Add(Small("Delete", () =>
        {
            if (Board.Palettes.Count <= 1) return;
            Change(() =>
            {
                Board.Palettes.RemoveAt(Board.ActivePalette);
                Board.ActivePalette = Math.Min(Board.ActivePalette, Board.Palettes.Count - 1);
            }, false);
            PopulateSwatches();
        }));
        var export = Small("Export .ase", ExportPalette);
        export.ToolTip = "Save the palette as Adobe Swatch Exchange for import into Photoshop Swatches.";
        palettes.Children.Add(export);
        ColorBody.Children.Add(palettes);
        ColorBody.Children.Add(palette);
        pickedColors.AddRange(prefs.PickerHistory.Take(40));
        UpdateSwatch(null);
    }

    void ExportPalette()
    {
        if (Board.Palette.Count == 0) { Tell("The palette is empty. Add a color first."); return; }
        string name = Board.Palettes[Board.ActivePalette].Name;
        string file = string.Concat(name.Select(ch => System.IO.Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
        var dialog = new SaveFileDialog { Title = "Export Palette", Filter = "Adobe Swatch Exchange|*.ase", DefaultExt = ".ase", AddExtension = true,
            FileName = file.Length == 0 ? "Palette" : file };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            byte[] data = Swatches.Ase(name, Board.Palette);
            Storage.Atomic(dialog.FileName, stream => stream.Write(data));
            Tell("Palette exported · import it from the Swatches panel in Photoshop.");
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { Tell("Export failed · " + ex.Message); }
    }

    void ShowStudy(object sender, RoutedEventArgs e) => SwitchTab(false);
    void ShowColor(object sender, RoutedEventArgs e) => SwitchTab(true);
    void SwitchTab(bool color)
    {
        colorMode = color;
        StudyBody.Visibility = color ? Visibility.Collapsed : Visibility.Visible;
        ColorBody.Visibility = color ? Visibility.Visible : Visibility.Collapsed;
        if (color) PopulateSwatches();
        else QueueAnalysis();
        UpdateUi();
    }

    void InspectorClicked(object sender, RoutedEventArgs e)
    {
        inspector = !inspector;
        UpdateUi();
        QueueAnalysis();
    }

    void PickerClicked(object sender, RoutedEventArgs e) => TogglePicker();
    void TogglePicker()
    {
        picker = !picker;
        if (picker) { inspector = true; SwitchTab(true); canvas.Focus(); }
        else magnifier.Sample = lastSample;
        UpdateUi();
        Tell(picker ? "Eyedropper active · click to sample · Esc to exit" : "Eyedropper off.");
    }

    void OriginalClicked(object sender, RoutedEventArgs e) => SetOriginal(!showOriginal, true);

    void SetOriginal(bool on, bool announce)
    {
        if (showOriginal == on) return;
        showOriginal = on;
        UpdateUi();
        QueueAnalysis();
        if (picker) PreviewColor();
        if (announce) Tell(on ? "Compare on · showing the original without adjustments, flips, or grid." : "Compare off · showing the adjusted image.");
    }

    void PreviewColor()
    {
        if (!picker || canvas.Hover is not Point point) { magnifier.Sample = lastSample; return; }
        var preview = canvas.Preview(point, prefs.SampleArea, SampleOriginal);
        magnifier.Sample = preview;
        UpdateSwatch(preview?.Color ?? lastColor);
    }

    async Task Pick(Point point)
    {
        if (picking) return;
        picking = true;
        try
        {
            var sample = await canvas.SampleAt(point, prefs.SampleArea, SampleOriginal);
            if (sample?.Color is not Rgb color)
            {
                Tell("No visible pixel to sample.");
                return;
            }
            lastSample = sample;
            magnifier.Sample = sample;
            string source = SampleOriginal ? " · original" : "";
            if (UseSwatch(color))
                Tell(color.Hex + " · " + sample.Name + source + " · Photoshop Sync");
            else if (fileBridge == null)
                Tell(color.Hex + " · " + sample.Name + source);
        }
        catch (Exception ex) { Tell("Sampling failed · " + ex.Message); }
        finally { picking = false; }
    }

    bool UseSwatch(Rgb color)
    {
        lastColor = color;
        pickedColors.Remove(color);
        pickedColors.Insert(0, color);
        if (pickedColors.Count > 40) pickedColors.RemoveAt(40);
        UpdateSwatch(color);
        PopulateSwatches();
        return PublishSync(color);
    }

    void Copy(string value)
    {
        try { Clipboard.SetText(value); Tell(value + " copied."); }
        catch (System.Runtime.InteropServices.COMException ex) { Tell(ex.Message); }
    }

    void UpdateSwatch(Rgb? rgb)
    {
        swatchBlock.Background = rgb is Rgb color ? BoardCanvas.Fill(color.Hex) : BoardCanvas.Fill("#202020");
        if (rgb is Rgb sampled)
        {
            var (gray, value) = Pixels.Value(sampled);
            valueBlock.Background = BoardCanvas.Fill(gray.Hex);
            valueLabel.Text = "V " + value.ToString("0.0", CultureInfo.CurrentCulture);
            valueLabel.Foreground = value >= 5.5 ? BoardCanvas.Fill("#111111") : BoardCanvas.Fill("#F2F2F2");
            swatchValue.Text = string.Join("\n", new[] { "HEX", "RGB", "HSV", "HSL" }.Select(n => n + "  " + Representation(sampled, n))) +
                "\nValue  " + value.ToString("0.0", CultureInfo.CurrentCulture) + " / 10 · L* " +
                (value * 10).ToString("0", CultureInfo.CurrentCulture);
        }
        else
        {
            valueBlock.Background = BoardCanvas.Fill("#202020");
            valueLabel.Text = "";
            swatchValue.Text = "No color sampled";
        }
    }

    static string Representation(Rgb color, string format)
    {
        var (h, s, v, sl, l) = color.Cylindrical();
        return format switch
        {
            "RGB" => $"{color.R}, {color.G}, {color.B}",
            "HSV" => $"{h:0.#}°, {s:P1}, {v:P1}",
            "HSL" => $"{h:0.#}°, {sl:P1}, {l:P1}",
            _ => color.Hex
        };
    }

    void RenamePalette(bool create)
    {
        if (create && Board.Palettes.Count >= 32) return;
        var dialog = MakeDialog(create ? "New Palette" : "Rename Palette", 365, 170);
        var body = new StackPanel { Margin = new Thickness(16) };
        var input = new TextBox { Text = create ? "" : Board.Palettes[Board.ActivePalette].Name,
            MaxLength = 64, Height = 27, Margin = new Thickness(0, 0, 0, 9) };
        body.Children.Add(input);
        var apply = Small("Save", () =>
        {
            var title = input.Text.Trim();
            if (title.Length == 0) return;
            Change(() =>
            {
                if (create)
                {
                    Board.Palettes.Add(new PaletteSet { Name = title });
                    Board.ActivePalette = Board.Palettes.Count - 1;
                }
                else Board.Palettes[Board.ActivePalette].Name = title;
            }, false);
            PopulateSwatches();
            dialog.Close();
        });
        apply.IsDefault = true;
        body.Children.Add(apply);
        dialog.Content = body;
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        dialog.ShowDialog();
    }

    void PopulateSwatches()
    {
        refreshingPalette = true;
        palettePicker.ItemsSource = Board.Palettes.Select(p => p.Name).ToArray();
        palettePicker.SelectedIndex = Board.ActivePalette;
        refreshingPalette = false;
        colorHistory.Children.Clear();
        palette.Children.Clear();
        foreach (var item in pickedColors) colorHistory.Children.Add(Swatch(item, () => UseSwatch(item)));
        foreach (var item in Board.Palette)
        {
            Button button = Swatch(item, () => UseSwatch(item));
            var menu = CreateMenu();
            SetMenuEntries(menu, Entry("Remove from Palette", () =>
            {
                Change(() => Board.Palette.Remove(item), false);
                PopulateSwatches();
            }));
            button.ContextMenu = menu;
            palette.Children.Add(button);
        }
    }

    Button Swatch(Rgb value, Action click)
    {
        var button = Small("", click);
        button.Style = (Style)FindResource("ColorSwatch");
        button.Background = BoardCanvas.Fill(value.Hex);
        button.Width = 25;
        button.Height = 25;
        button.Padding = new Thickness(0);
        button.MinHeight = 25;
        button.Margin = new Thickness(0, 0, 4, 4);
        button.ToolTip = value.Hex;
        AutomationProperties.SetName(button, value.Hex);
        return button;
    }

    sealed class Magnifier : FrameworkElement
    {
        BoardCanvas.Sample? sample;
        public BoardCanvas.Sample? Sample { set { sample = value; InvalidateVisual(); } }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(BoardCanvas.Fill("#1E1E1E"), null, new Rect(RenderSize));
            if (sample is not { } data) return;
            byte[] pixels = new byte[11 * 11 * 4];
            for (int y = -5; y <= 5; y++)
            for (int x = -5; x <= 5; x++)
            {
                if (data.Raster.Read(data.X + x, data.Y + y) is not Rgb c) continue;
                int i = ((y + 5) * 11 + x + 5) * 4;
                pixels[i] = c.B; pixels[i + 1] = c.G; pixels[i + 2] = c.R; pixels[i + 3] = 255;
            }
            var bitmap = BitmapSource.Create(11, 11, 96, 96, PixelFormats.Bgra32, null, pixels, 44);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            double cell = Math.Floor(Math.Min(ActualWidth, ActualHeight) / 11);
            double left = Math.Round((ActualWidth - cell * 11) / 2), top = Math.Round((ActualHeight - cell * 11) / 2);
            dc.DrawImage(bitmap, new Rect(left, top, cell * 11, cell * 11));
            var box = new Rect(left + 5 * cell, top + 5 * cell, cell, cell);
            dc.DrawRectangle(null, new Pen(Brushes.Black, 3), box);
            dc.DrawRectangle(null, new Pen(Brushes.White, 1), box);
        }
    }
}
