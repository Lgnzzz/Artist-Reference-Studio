using System.Security.Cryptography;
using System.Text.Json;

namespace Ars.Core;

public sealed class FileColorBridge
{
    readonly string path;
    readonly string session = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
    long sequence;

    public FileColorBridge(string path)
    {
        this.path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Write(new { active = true, session, seq = sequence });
    }

    public void Publish(Rgb color)
    {
        var (l, a, b) = color.Lab();
        Write(new { active = true, session, seq = ++sequence, hex = color.Hex, l, a, b });
    }

    public void Close() => Write(new { active = false, session, seq = sequence });

    void Write<T>(T data)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data);
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                // Keep the same file so Photoshop's persistent file permission can be reused.
                using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
                stream.Write(bytes);
                stream.SetLength(bytes.Length);
                return;
            }
            catch (IOException) when (attempt < 3) { Thread.Sleep(12); }
        }
    }
}
