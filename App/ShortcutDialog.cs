using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Ars;

public partial class MainWindow
{
    const string ShortcutHint = "Click a shortcut field, then press the key or combination you want to assign.";

    static bool CanAssign(Shortcut shortcut, Binding gesture)
    {
        if (gesture == StandaloneAlt) return shortcut.Id == "SampleGlobal";
        if (gesture is { Key: Key.Escape, Modifiers: ModifierKeys.None }) return shortcut.Id == "ResetRotation";
        return !shortcut.Global || gesture.Modifiers != ModifierKeys.None;
    }

    static readonly (string Title, string[] Ids)[] ShortcutGroups =
    [
        ("Color and Comparison", ["SampleGlobal", "Picker", "Original"]),
        ("Study", ["Gray", "Poster", "Squint", "FlipY", "CopyStudy", "PasteStudy"]),
        ("Transform and Arrange", ["Flip", "Rotate", "ResetRotation", "Lock", "Arrange"]),
        ("View and Window", ["Painting", "Topmost", "ClickThrough", "Interface", "Fit", "ZoomIn", "ZoomOut", "Fullscreen"]),
        ("Board and Editing", ["New", "Open", "Save", "SaveAs", "Import", "Paste", "Undo", "Redo", "SelectAll", "Group", "Ungroup", "Duplicate", "Delete"])
    ];

    static string DescribeBinding(Binding binding)
    {
        if (binding == StandaloneAlt) return "Alt";
        if (binding.Modifiers == ModifierKeys.None) return binding.Key.ToString();
        string modifiers = new ModifierKeysConverter().ConvertToInvariantString(binding.Modifiers)!;
        return modifiers + "+" + binding.Key;
    }

    void ShortcutDialog()
    {
        var dialog = MakeDialog("Shortcuts", 570, 700, closeOnEscape: false);
        var area = new DockPanel { Margin = new Thickness(16) };
        var search = new TextBox { Height = 30, ToolTip = "Search commands" };
        AutomationProperties.SetName(search, "Search commands");
        var searchHint = new TextBlock { Text = "Search commands…", Foreground = StudioTheme.Brush("MutedBrush"), IsHitTestVisible = false,
            Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var searchBox = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        searchBox.Children.Add(search);
        searchBox.Children.Add(searchHint);
        DockPanel.SetDock(searchBox, Dock.Top);
        area.Children.Add(searchBox);
        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        area.Children.Add(footer);

        var hint = new TextBlock
        {
            Text = ShortcutHint, TextWrapping = TextWrapping.Wrap, MinHeight = 34,
            Foreground = StudioTheme.Brush("MutedBrush"), Margin = new Thickness(0, 0, 0, 7)
        };
        AutomationProperties.SetLiveSetting(hint, AutomationLiveSetting.Polite);
        footer.Children.Add(hint);
        var actions = new WrapPanel();
        footer.Children.Add(actions);
        var body = new StackPanel();
        area.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var draft = Keys.ToDictionary(shortcut => shortcut.Id, shortcut => GestureLabel(shortcut.Id));
        var fields = new Dictionary<string, Button>();
        var lines = new List<(Shortcut Shortcut, FrameworkElement Line, TextBlock Header)>();
        Shortcut? recording = null;
        bool altPressed = false, applied = false;

        var grouped = ShortcutGroups.Select(group => (group.Title, Items: group.Ids.Select(id => Keys.FirstOrDefault(k => k.Id == id))
            .OfType<Shortcut>().ToList())).ToList();
        var listed = grouped.SelectMany(group => group.Items).ToHashSet();
        var others = Keys.Where(k => !listed.Contains(k)).ToList();
        if (others.Count > 0) grouped.Add(("Other Commands", others));

        foreach (var (groupTitle, items) in grouped)
        {
            var header = new TextBlock { Text = groupTitle, FontSize = 12, FontWeight = FontWeights.SemiBold,
                Foreground = StudioTheme.Brush("MutedBrush"), Margin = new Thickness(0, body.Children.Count == 0 ? 0 : 14, 0, 4) };
            body.Children.Add(header);
            foreach (Shortcut shortcut in items) AddLine(shortcut, header);
        }

        search.TextChanged += (_, _) =>
        {
            string query = search.Text.Trim();
            searchHint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var (shortcut, line, _) in lines)
                line.Visibility = query.Length == 0 || shortcut.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                    draft[shortcut.Id].Contains(query, StringComparison.CurrentCultureIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
            foreach (var header in lines.Select(item => item.Header).Distinct())
                header.Visibility = lines.Any(item => item.Header == header && item.Line.Visibility == Visibility.Visible)
                    ? Visibility.Visible : Visibility.Collapsed;
        };

        void AddLine(Shortcut shortcut, TextBlock header)
        {
            var line = new DockPanel { Margin = new Thickness(0, 2, 10, 2) };
            var clear = Small("×", () =>
            {
                StopRecording();
                draft[shortcut.Id] = "";
                RefreshField(shortcut);
                hint.Text = $"Shortcut cleared for {shortcut.Title}. Click Apply to save.";
            });
            clear.Width = 30;
            clear.Padding = new Thickness(0);
            clear.ToolTip = "Clear shortcut for " + shortcut.Title;
            DockPanel.SetDock(clear, Dock.Right);
            line.Children.Add(clear);

            Button edit = Small("", () =>
            {
                StopRecording();
                recording = shortcut;
                RefreshField(shortcut);
                fields[shortcut.Id].Focus();
                hint.Text = "Remap Mode · " + shortcut.Title + "\nPress a key or combination.";
            });
            edit.Width = 156;
            edit.Padding = new Thickness(5, 3, 5, 3);
            DockPanel.SetDock(edit, Dock.Right);
            line.Children.Add(edit);
            fields.Add(shortcut.Id, edit);
            RefreshField(shortcut);

            line.Children.Add(new TextBlock
            {
                Text = shortcut.Title + (shortcut.Global ? "  ·  global" : ""),
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = shortcut.Title
            });
            body.Children.Add(line);
            lines.Add((shortcut, line, header));
        }

        dialog.PreviewKeyDown += (_, e) =>
        {
            Key key = EventKey(e);
            var modifiers = Keyboard.Modifiers;
            if (recording == null)
            {
                if (key == Key.Escape && modifiers == ModifierKeys.None)
                {
                    e.Handled = true;
                    dialog.Close();
                }
                return;
            }

            e.Handled = true;
            if (e.IsRepeat) return;
            if (key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or
                Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            {
                altPressed = key == Key.LeftAlt && modifiers is (ModifierKeys.None or ModifierKeys.Alt);
                return;
            }

            altPressed = false;
            if (key == Key.Escape && modifiers == ModifierKeys.None && recording.Id != "ResetRotation")
            {
                StopRecording();
                hint.Text = ShortcutHint;
                return;
            }
            if (key is not (Key.None or Key.System or Key.ImeProcessed or Key.DeadCharProcessed))
                Capture(new Binding(key, modifiers));
        };

        dialog.PreviewKeyUp += (_, e) =>
        {
            if (recording == null) return;
            e.Handled = true;
            if (EventKey(e) != Key.LeftAlt || !altPressed) return;
            altPressed = false;
            Capture(StandaloneAlt);
        };

        dialog.Deactivated += (_, _) =>
        {
            if (recording == null) return;
            StopRecording();
            hint.Text = ShortcutHint;
        };

        var applyButton = Small("Apply", Apply);
        applyButton.Style = (Style)FindResource("PrimaryButton");
        actions.Children.Add(applyButton);
        actions.Children.Add(Small("Restore Defaults", () =>
        {
            StopRecording();
            foreach (Shortcut shortcut in Keys)
            {
                draft[shortcut.Id] = shortcut.Default;
                RefreshField(shortcut);
            }
            hint.Text = "Default shortcuts loaded. Click Apply to save.";
        }));
        actions.Children.Add(Small("Close", dialog.Close));
        dialog.Content = area;

        // A registered global shortcut would otherwise be delivered to the main window while recording.
        UnregisterKeys();
        try { dialog.ShowDialog(); }
        finally { if (!applied) RegisterKeys(); }

        void Capture(Binding gesture)
        {
            if (recording is not { } current) return;
            string value = DescribeBinding(gesture);
            if (Gesture(value) != gesture || !CanAssign(current, gesture))
            {
                hint.Text = current.Global
                    ? "Remap Mode · try a combination with Ctrl, Alt, Shift, or Win."
                    : "Remap Mode · choose another key for this command.";
                return;
            }
            // The new assignment wins: the command that used the same keys is left unassigned.
            var previous = Keys.FirstOrDefault(other => other != current && Gesture(draft[other.Id]) == gesture);
            if (previous != null)
            {
                draft[previous.Id] = "";
                RefreshField(previous);
            }
            draft[current.Id] = value;
            StopRecording();
            hint.Text = previous == null
                ? $"{current.Title} · {value}. Click Apply to save."
                : $"{current.Title} · {value}. Moved from {previous.Title}. Click Apply to save.";
        }

        void RefreshField(Shortcut shortcut)
        {
            bool active = recording == shortcut;
            Button field = fields[shortcut.Id];
            string value = draft[shortcut.Id];
            field.Content = active ? "Press keys…" : value.Length == 0 ? "Unassigned" : value;
            StudioTheme.SetIsActive(field, active);
            AutomationProperties.SetName(field, $"{shortcut.Title}, {field.Content}");
        }

        void StopRecording()
        {
            if (recording is not { } current) return;
            recording = null;
            altPressed = false;
            RefreshField(current);
        }

        void Apply()
        {
            StopRecording();
            var seen = new Dictionary<Binding, Shortcut>();
            foreach (Shortcut shortcut in Keys)
            {
                string value = draft[shortcut.Id];
                if (value.Length == 0) continue;
                var gesture = Gesture(value);
                if (gesture == null || !CanAssign(shortcut, gesture))
                {
                    hint.Text = "Invalid shortcut · " + shortcut.Title;
                    fields[shortcut.Id].Focus();
                    return;
                }
                if (seen.TryGetValue(gesture, out Shortcut? other))
                {
                    hint.Text = $"{value} is assigned to both {other.Title} and {shortcut.Title}.";
                    fields[shortcut.Id].Focus();
                    return;
                }
                seen.Add(gesture, shortcut);
            }

            var changedGlobal = Keys.Where(shortcut => shortcut.Global && draft[shortcut.Id].Length > 0 &&
                Gesture(draft[shortcut.Id]) != Gesture(GestureLabel(shortcut.Id))).ToArray();
            var previous = prefs.Shortcuts;
            prefs.Shortcuts = new Dictionary<string, string>(draft);
            RegisterKeys(reportErrors: false);
            var unavailable = changedGlobal.FirstOrDefault(shortcut => !IsShortcutRegistered(shortcut.Id));
            if (unavailable != null)
            {
                prefs.Shortcuts = previous;
                UnregisterKeys();
                hint.Text = $"Windows couldn’t register {draft[unavailable.Id]}. Choose another combination.";
                fields[unavailable.Id].Focus();
                return;
            }
            if (!StorePrefs())
            {
                prefs.Shortcuts = previous;
                UnregisterKeys();
                hint.Text = "Couldn’t save preferences. Check that the app’s data folder is writable.";
                return;
            }

            applied = true;
            Tell("Shortcuts saved.");
            dialog.Close();
        }
    }
}
