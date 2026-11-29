using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ars.Core;

public sealed class Storage(string folder)
{
    static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".webp", ".tif", ".tiff", ".bmp", ".gif"];
    public const long AssetLimit = 256L * 1024 * 1024;
    /// <summary>Most image data one board may unpack, counted on the bytes actually written.</summary>
    public const long BoardLimit = 16L * 1024 * 1024 * 1024;
    /// <summary>Free space always left on the drive when a board is unpacked.</summary>
    public const long FreeSpaceReserve = 2L * 1024 * 1024 * 1024;
    public const int NameLimit = 260;
    string AssetFolder => Path.Combine(folder, "Assets");
    string Recovery => Path.Combine(folder, "Recovery.json");

    public string AssetPath(string key)
    {
        if (!ValidKey(key)) throw new InvalidDataException("Invalid image identifier.");
        return Path.Combine(AssetFolder, key);
    }

    static bool ValidKey(string key) => key is not null && key.Length >= 68 && key.Length <= 70 &&
        Extensions.Contains(key[64..]) && key[..64].All(Uri.IsHexDigit);

    public string Import(string path)
    {
        using var file = File.OpenRead(path);
        return Import(file, Path.GetExtension(path));
    }

    public string Import(Stream source, string extension, string? expected = null) => Import(source, extension, expected, out _);

    public string Import(Stream source, string extension, string? expected, out long written)
    {
        written = 0;
        extension = extension.ToLowerInvariant();
        if (!Extensions.Contains(extension)) throw new InvalidDataException("Unsupported image format.");
        Directory.CreateDirectory(AssetFolder);
        string temporary = Path.Combine(AssetFolder, Guid.NewGuid() + ".part");
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long length = 0;
            using (var output = File.Create(temporary))
            {
                byte[] buffer = new byte[131072];
                for (int count; (count = source.Read(buffer, 0, buffer.Length)) != 0;)
                {
                    if ((length += count) > AssetLimit) throw new InvalidDataException("The image file exceeds 256 MB.");
                    hash.AppendData(buffer.AsSpan(0, count));
                    output.Write(buffer, 0, count);
                }
            }
            written = length;
            string key = Convert.ToHexStringLower(hash.GetHashAndReset()) + extension;
            if (expected != null && !StringComparer.Ordinal.Equals(expected, key))
                throw new InvalidDataException("An image in the board is corrupted.");
            try { File.Move(temporary, AssetPath(key)); }
            catch (IOException) when (File.Exists(AssetPath(key))) { }
            return key;
        }
        finally { File.Delete(temporary); }
    }

    public void Save(string path, Board board)
    {
        Atomic(path, stream =>
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create, true);
            using (var manifest = archive.CreateEntry("board.json", CompressionLevel.Fastest).Open())
                JsonSerializer.Serialize(manifest, board, Board.JsonOptions);
            foreach (string asset in board.References.Select(r => r.Asset).Distinct())
                archive.CreateEntryFromFile(AssetPath(asset), "assets/" + asset, CompressionLevel.NoCompression);
        });
    }

    public Board Open(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var entry = archive.GetEntry("board.json") ?? throw new InvalidDataException("The board index is missing.");
        const int IndexLimit = 8 * 1024 * 1024;
        if (entry.Length > IndexLimit) throw new InvalidDataException("The board index is too large.");
        Board board;
        using (var manifest = entry.Open())
        {
            // The declared size can be forged: read at most the limit plus one byte before parsing.
            var index = new MemoryStream();
            byte[] buffer = new byte[81920];
            for (int count; (count = manifest.Read(buffer, 0, buffer.Length)) != 0;)
            {
                if (index.Length + count > IndexLimit) throw new InvalidDataException("The board index is too large.");
                index.Write(buffer, 0, count);
            }
            index.Position = 0;
            board = ReadBoard(index);
        }
        // The sizes declared inside a zip can be forged, so the limits count the bytes actually written.
        // Images added by a board that fails to open are removed again.
        long total = 0;
        var added = new List<string>();
        try
        {
            foreach (string key in board.References.Select(r => r.Asset).Distinct())
            {
                var asset = archive.GetEntry("assets/" + key) ?? throw new InvalidDataException("An image is missing from the board.");
                if (asset.Length > AssetLimit) throw new InvalidDataException("The image archive exceeds the size limit.");
                if (File.Exists(AssetPath(key))) continue;
                if (FreeSpace() is long free && free - Math.Max(asset.Length, 0) < FreeSpaceReserve)
                    throw new IOException("Not enough free disk space to open this board.");
                using var data = asset.Open();
                Import(data, Path.GetExtension(key), key, out long written);
                added.Add(key);
                if ((total += written) > BoardLimit) throw new InvalidDataException("The image archive exceeds the size limit.");
            }
        }
        catch
        {
            foreach (string key in added)
                try { File.Delete(AssetPath(key)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        board.RecoveryTarget = null;
        return board;
    }

    long? FreeSpace()
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(AssetFolder))!).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    static Board ReadBoard(Stream stream)
    {
        var board = JsonSerializer.Deserialize<Board>(stream) ?? throw new InvalidDataException("The board is empty or invalid.");
        if (board.Version != 1 || board.References is null || board.Palettes is null ||
            board.References.Count > 5000 || board.Palettes.Count is < 1 or > 32 ||
            board.ActivePalette < 0 || board.ActivePalette >= board.Palettes.Count ||
            board.Palettes.Any(p => p is null || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 64 || p.Colors is null || p.Colors.Count > 128) ||
            !double.IsFinite(board.Zoom) || board.Zoom is < .00001 or > 1024 ||
            !double.IsFinite(board.OffsetX) || !double.IsFinite(board.OffsetY))
            throw new InvalidDataException("Unsupported board version or dimensions.");
        var ids = new HashSet<Guid>();
        foreach (var item in board.References)
        {
            if (item is null || !ids.Add(item.Id) || !ValidKey(item.Asset) || item.Study is null ||
                item.Name is null || !double.IsFinite(item.X) || !double.IsFinite(item.Y) || Math.Abs(item.X) > 1e15 || Math.Abs(item.Y) > 1e15 ||
                !double.IsFinite(item.Angle) || Math.Abs(item.Angle) > 360 || !double.IsFinite(item.Width) || !double.IsFinite(item.Height) || item.Width < 1 || item.Height < 1 || item.Width > 1e7 || item.Height > 1e7 ||
                new[] { item.Crop.Left, item.Crop.Right, item.Crop.Top, item.Crop.Bottom }.Any(x => !double.IsFinite(x) || x < 0) ||
                item.Crop.Width < .02 || item.Crop.Height < .02)
                throw new InvalidDataException("A reference contains invalid data.");
            // File names are at most 255 characters; longer names only come from edited files and are shortened.
            if (item.Name.Length > NameLimit) item.Name = item.Name[..NameLimit];
            var s = item.Study;
            if (s.Posterize is < 0 or > 16 || s.GridColumns is < 0 or > 24 || s.GridRows is < 0 or > 24 ||
                new[] { s.Tonal, s.Chroma, s.Detail, s.GridOpacity }.Any(x => !double.IsFinite(x) || x is < 0 or > 1) ||
                !double.IsFinite(s.Blur) || !double.IsFinite(s.Exposure) || s.Blur is < 0 or > 40 || s.Exposure is < -4 or > 4 ||
                new[] { s.Contrast, s.Saturation, s.Temperature }.Any(x => !double.IsFinite(x) || x is < -1 or > 1))
                throw new InvalidDataException("Invalid study adjustments.");
        }
        return board;
    }

    public bool HasRecovery => File.Exists(Recovery);
    public Board Recover()
    {
        using var stream = File.OpenRead(Recovery);
        var board = ReadBoard(stream);
        if (board.References.Any(r => !File.Exists(AssetPath(r.Asset))))
            throw new InvalidDataException("The recovery copy is missing images.");
        return board;
    }

    public void SaveRecovery(string snapshot) => Atomic(Recovery, stream =>
        stream.Write(Encoding.UTF8.GetBytes(snapshot)));

    public void ClearRecovery() => File.Delete(Recovery);

    public void Prune(IEnumerable<string> keep)
    {
        if (!Directory.Exists(AssetFolder)) return;
        var retained = keep.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(AssetFolder))
            if (!retained.Contains(Path.GetFileName(file))) File.Delete(file);
    }

    public static void Atomic(string path, Action<FileStream> write)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        string temp = Path.Combine(directory, "." + Guid.NewGuid() + ".tmp");
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew))
            {
                write(output);
                output.Flush(true);
            }
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
}
