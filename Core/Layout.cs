namespace Ars.Core;

public static class Layout
{
    /// <summary>
    /// Shelf packing: rows filled left to right, tallest items first, aiming at a roughly square block.
    /// Returns the new top-left corner of each input box, in input order.
    /// </summary>
    public static (double X, double Y)[] Pack(IReadOnlyList<(double X, double Y, double Width, double Height)> boxes, double gap)
    {
        if (boxes.Count == 0) return [];
        double left = boxes.Min(b => b.X), top = boxes.Min(b => b.Y);
        double area = boxes.Sum(b => (b.Width + gap) * (b.Height + gap));
        double rowWidth = Math.Max(boxes.Max(b => b.Width), Math.Sqrt(area) * 1.25);
        var order = Enumerable.Range(0, boxes.Count).OrderByDescending(i => boxes[i].Height).ThenBy(i => boxes[i].Y).ThenBy(i => boxes[i].X).ToArray();
        var result = new (double X, double Y)[boxes.Count];
        double x = 0, y = 0, shelf = 0;
        foreach (int i in order)
        {
            var b = boxes[i];
            if (x > 0 && x + b.Width > rowWidth)
            {
                x = 0;
                y += shelf + gap;
                shelf = 0;
            }
            result[i] = (left + x, top + y);
            x += b.Width + gap;
            shelf = Math.Max(shelf, b.Height);
        }
        return result;
    }
}
