using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ars.Core;

public readonly record struct Crop(double Left, double Top, double Right, double Bottom)
{
    public double Width => 1 - Left - Right;
    public double Height => 1 - Top - Bottom;
}

public sealed record Study
{
    public bool Gray { get; set; }
    public int Posterize { get; set; }
    public double Tonal { get; set; }
    public double Chroma { get; set; }
    public double Detail { get; set; }
    public bool Squint { get; set; }
    public double Blur { get; set; }
    public double Exposure { get; set; }
    public double Contrast { get; set; }
    public double Saturation { get; set; }
    public double Temperature { get; set; }
    public bool FlipX { get; set; }
    public bool FlipY { get; set; }
    public int GridColumns { get; set; }
    public int GridRows { get; set; }
    public double GridOpacity { get; set; } = .40;
    public bool GridDark { get; set; }

    public Study PixelKey() => this with { FlipX = false, FlipY = false, GridColumns = 0, GridRows = 0, GridOpacity = .40, GridDark = false };

    /// <summary>True when the reference is shown differently from its original pixels or framing.</summary>
    public bool Visible => PixelKey() != new Study() || FlipX || FlipY || GridColumns > 1 || GridRows > 1;
}

public sealed class Reference
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Asset { get; set; } = "";
    public string Name { get; set; } = "";
    public Guid? Group { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 520;
    public double Height { get; set; } = 390;
    public double Angle { get; set; }
    public Crop Crop { get; set; }
    public Study Study { get; set; } = new();
    public bool Locked { get; set; }
}

public sealed class PaletteSet
{
    public string Name { get; set; } = "Palette";
    public List<Rgb> Colors { get; set; } = [];
}

public sealed class Board
{
    public int Version { get; set; } = 1;
    public List<Reference> References { get; set; } = [];
    public List<PaletteSet> Palettes { get; set; } = [new()];
    public int ActivePalette { get; set; }
    [JsonIgnore] public List<Rgb> Palette => Palettes[ActivePalette].Colors;
    public double Zoom { get; set; } = 1;
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public string? RecoveryTarget { get; set; }

    public static JsonSerializerOptions JsonOptions { get; } = new() { WriteIndented = true };
}

public sealed class History
{
    readonly List<string> undo = [];
    readonly List<string> redo = [];
    public static string Capture(Board board) => JsonSerializer.Serialize(board, Board.JsonOptions);
    public void Remember(string before, Board after)
    {
        if (before == Capture(after)) return;
        undo.Add(before);
        if (undo.Count > 70) undo.RemoveAt(0);
        redo.Clear();
    }
    public Board? Step(Board board, bool forward)
    {
        var from = forward ? redo : undo;
        var to = forward ? undo : redo;
        if (from.Count == 0) return null;
        to.Add(Capture(board));
        var snapshot = from[^1];
        from.RemoveAt(from.Count - 1);
        var previous = JsonSerializer.Deserialize<Board>(snapshot)!;
        previous.Zoom = board.Zoom;
        previous.OffsetX = board.OffsetX;
        previous.OffsetY = board.OffsetY;
        return previous;
    }
}
