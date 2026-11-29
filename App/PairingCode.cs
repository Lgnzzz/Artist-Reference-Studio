using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Ars;

/// <summary>
/// The Photoshop pairing code. Settings.json keeps it encrypted with Windows DPAPI for the current user, so the
/// file alone does not reveal it: another Windows account or another PC can't decrypt it and simply gets a new code.
/// </summary>
static class PairingCode
{
    static readonly byte[] Entropy = "Artist Reference Studio pairing code"u8.ToArray();
    const int UiForbidden = 1;

    public static string New() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public static bool Valid(string? code) => code is { Length: 32 } && code.All(Uri.IsHexDigit);

    /// <summary>Base64 of the encrypted code, or null if Windows can't encrypt it.</summary>
    public static string? Protect(string code) =>
        Dpapi(Encoding.ASCII.GetBytes(code), protect: true) is { } sealedCode ? Convert.ToBase64String(sealedCode) : null;

    /// <summary>The code, or null if the value is missing, damaged or was encrypted by another user or PC.</summary>
    public static string? Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        byte[] data;
        try { data = Convert.FromBase64String(value); }
        catch (FormatException) { return null; }
        return Dpapi(data, protect: false) is { } plain && Encoding.ASCII.GetString(plain) is var code && Valid(code) ? code : null;
    }

    static byte[]? Dpapi(byte[] data, bool protect)
    {
        var dataHandle = GCHandle.Alloc(data, GCHandleType.Pinned);
        var entropyHandle = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        try
        {
            var input = new DataBlob { Size = data.Length, Data = dataHandle.AddrOfPinnedObject() };
            var entropy = new DataBlob { Size = Entropy.Length, Data = entropyHandle.AddrOfPinnedObject() };
            DataBlob output;
            bool ok;
            try
            {
                ok = protect
                    ? CryptProtectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
            if (!ok || output.Data == IntPtr.Zero) return null;
            try
            {
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally { LocalFree(output.Data); }
        }
        finally
        {
            dataHandle.Free();
            entropyHandle.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptProtectData(ref DataBlob input, IntPtr description, ref DataBlob entropy, IntPtr reserved,
        IntPtr prompt, int flags, out DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, ref DataBlob entropy, IntPtr reserved,
        IntPtr prompt, int flags, out DataBlob output);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
}
