using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Ars.Core;

namespace Ars;

sealed partial class BoardCanvas
{
    enum Gesture { None, Pan, Move, Resize, Rotate, Marquee }
    Gesture gesture;
    Point start, current;
    double originX, originY, width, height;
    Point anchor;
    ReviewSnapshot? before;
    Reference? editing;
    Dictionary<Guid, Point> positions = [];
    HashSet<Guid> selectionBefore = [];
    sealed record ReviewSnapshot(string State);

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton is not (MouseButton.Left or MouseButton.Middle) || gesture != Gesture.None) return;
        Focus();
        start = current = e.GetPosition(this);
        if (e.ChangedButton == MouseButton.Middle || Keyboard.IsKeyDown(Key.Space))
        {
            gesture = Gesture.Pan;
            originX = Board.OffsetX;
            originY = Board.OffsetY;
        }
        else if (PickerActive)
        {
            Picked?.Invoke(start);
            e.Handled = true;
            return;
        }
        else if (!ReferenceOnly && !Compact && CheckHandle(start))
        {
            before = new(History.Capture(Board));
        }
        else
        {
            var hit = Hit(start);
            bool add = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (hit == null)
            {
                if (!add) Selection.Clear();
                selectionBefore = [.. Selection];
                gesture = Gesture.Marquee;
            }
            else
            {
                if (add) Select(hit, true);
                else if (!Selection.Contains(hit.Id)) Select(hit, false);
                if (!Selection.Contains(hit.Id)) { e.Handled = true; return; }
                before = new(History.Capture(Board));
                positions = Board.References.Where(r => Selection.Contains(r.Id) && !r.Locked).ToDictionary(r => r.Id, r => new Point(r.X, r.Y));
                gesture = Gesture.Move;
            }
            SelectionChanged?.Invoke();
        }
        CaptureMouse();
        Cursor = gesture == Gesture.Pan ? Cursors.ScrollAll : Cursors.Arrow;
        e.Handled = true;
    }

    bool CheckHandle(Point point)
    {
        if (Primary is not { } r || Selection.Count != 1 || r.Locked) return false;
        Point top = Screen(Corner(r, .5, 0));
        Point rotate = Rotate(top - new Vector(0, 24), top, r.Angle);
        if ((rotate - point).Length <= 10) gesture = Gesture.Rotate;
        else if ((Screen(Corner(r, 1, 1)) - point).Length <= 10)
        {
            gesture = Gesture.Resize;
            anchor = Corner(r, 0, 0);
            (width, height) = (r.Width, r.Height);
        }
        else return false;
        editing = r;
        return true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        current = e.GetPosition(this);
        Hover = current;
        if (PickerActive) HoverChanged?.Invoke();
        var delta = current - start;
        switch (gesture)
        {
            case Gesture.Pan:
                Board.OffsetX = originX + delta.X;
                Board.OffsetY = originY + delta.Y;
                break;
            case Gesture.Move:
                foreach (var r in Board.References.Where(r => positions.ContainsKey(r.Id)))
                {
                    r.X = positions[r.Id].X + delta.X / Board.Zoom;
                    r.Y = positions[r.Id].Y + delta.Y / Board.Zoom;
                }
                break;
            case Gesture.Rotate when editing is { } r:
                var c = Center(r);
                var mouse = World(current) - c;
                double angle = Math.Atan2(mouse.Y, mouse.X) * 180 / Math.PI + 90;
                r.Angle = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Math.Round(angle / 15) * 15 : angle;
                break;
            case Gesture.Resize when editing is { } r:
                Point projected = Rotate(World(current), anchor, -r.Angle);
                Vector local = projected - anchor;
                double max = Math.Min(1e7 / width, 1e7 / height);
                double ratio = Math.Clamp(Math.Max(local.X / width, local.Y / height), Math.Max(1 / width, 1 / height), max);
                r.Width = width * ratio;
                r.Height = height * ratio;
                Point center = Rotate(anchor + new Vector(r.Width / 2, r.Height / 2), anchor, r.Angle);
                (r.X, r.Y) = (center.X - r.Width / 2, center.Y - r.Height / 2);
                break;
            case Gesture.None:
                Cursor = PickerActive ? Cursors.Cross : Cursors.Arrow;
                return;
        }
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Hover = null;
        if (PickerActive) HoverChanged?.Invoke();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (gesture == Gesture.None || e.ChangedButton is not (MouseButton.Left or MouseButton.Middle)) return;
        if (gesture == Gesture.Marquee)
        {
            var box = new Rect(World(start), World(current));
            Selection.Clear();
            Selection.UnionWith(selectionBefore);
            if ((start - current).Length > 4)
                foreach (var r in Board.References.Where(r => box.IntersectsWith(Bounds(r))))
                    AddGroup(r);
            SelectionChanged?.Invoke();
        }
        EndGesture();
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndGesture();
    }

    void EndGesture()
    {
        if (gesture == Gesture.None) return;
        if (before is { } snapshot) Committed?.Invoke(snapshot.State);
        if (gesture == Gesture.Pan) Changed?.Invoke();
        bool edited = editing != null;
        gesture = Gesture.None;
        before = null;
        editing = null;
        if (edited) SelectionChanged?.Invoke();
        Cursor = PickerActive ? Cursors.Cross : Cursors.Arrow;
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (gesture != Gesture.None) return;
        ZoomAt(Math.Pow(1.18, e.Delta / 120d), e.GetPosition(this));
        e.Handled = true;
    }

    public void ZoomAt(double factor, Point? pivot = null)
    {
        Point center = pivot ?? new Point(ActualWidth / 2, ActualHeight / 2);
        Point world = World(center);
        Board.Zoom = Math.Clamp(Board.Zoom * factor, .00001, 1024);
        Board.OffsetX = center.X - world.X * Board.Zoom;
        Board.OffsetY = center.Y - world.Y * Board.Zoom;
        Changed?.Invoke();
        InvalidateVisual();
    }

    public void Fit() => Fit(Board.References.Where(r => Selection.Count == 0 || Selection.Contains(r.Id)));

    public void FitAll() => Fit(Board.References);

    void Fit(IEnumerable<Reference> items)
    {
        var subset = items.ToArray();
        if (subset.Length == 0) return;
        Rect all = Bounds(subset[0]);
        foreach (var r in subset.Skip(1)) all.Union(Bounds(r));
        double availableW = Math.Max(24, ActualWidth - 100), availableH = Math.Max(24, ActualHeight - 100);
        Board.Zoom = Math.Clamp(Math.Min(availableW / all.Width, availableH / all.Height), .00001, 1024);
        Board.OffsetX = ActualWidth / 2 - (all.Left + all.Width / 2) * Board.Zoom;
        Board.OffsetY = ActualHeight / 2 - (all.Top + all.Height / 2) * Board.Zoom;
        Changed?.Invoke();
        InvalidateVisual();
    }

    public void Select(Reference item, bool toggle, bool individual = false)
    {
        bool remove = toggle && Selection.Contains(item.Id);
        if (!toggle) Selection.Clear();
        if (individual || item.Group is not Guid group)
        {
            if (remove) Selection.Remove(item.Id);
            else Selection.Add(item.Id);
        }
        else
        {
            if (remove) Selection.ExceptWith(Board.References.Where(r => r.Group == group).Select(r => r.Id));
            else AddGroup(item);
        }
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    void AddGroup(Reference item)
    {
        Selection.Add(item.Id);
        if (item.Group is Guid group)
            Selection.UnionWith(Board.References.Where(r => r.Group == group).Select(r => r.Id));
    }

    public void SetSelection(IEnumerable<Guid> ids)
    {
        Selection.Clear();
        Selection.UnionWith(ids);
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public Point Placement(Point? screen = null)
        => World(screen ?? new Point(ActualWidth / 2, ActualHeight / 2));
}
