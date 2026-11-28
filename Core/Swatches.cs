using System.Buffers.Binary;
using System.Text;

namespace Ars.Core;

public static class Swatches
{
    /// <summary>Writes an Adobe Swatch Exchange file with one named group of RGB process colors.</summary>
    public static byte[] Ase(string group, IReadOnlyList<Rgb> colors)
    {
        using var stream = new MemoryStream();
        byte[] number = new byte[4];
        void U16(int value) { BinaryPrimitives.WriteUInt16BigEndian(number, (ushort)value); stream.Write(number, 0, 2); }
        void U32(int value) { BinaryPrimitives.WriteInt32BigEndian(number, value); stream.Write(number); }
        void F32(float value) { BinaryPrimitives.WriteSingleBigEndian(number, value); stream.Write(number); }
        static byte[] Name(string text)
        {
            var bytes = Encoding.BigEndianUnicode.GetBytes(text + "\0");
            var block = new byte[2 + bytes.Length];
            BinaryPrimitives.WriteUInt16BigEndian(block, (ushort)(bytes.Length / 2));
            bytes.CopyTo(block, 2);
            return block;
        }

        stream.Write("ASEF"u8);
        U16(1); U16(0);
        U32(colors.Count + 2);
        byte[] title = Name(group);
        U16(0xC001); U32(title.Length); stream.Write(title);
        foreach (Rgb color in colors)
        {
            byte[] label = Name(color.Hex);
            U16(0x0001); U32(label.Length + 4 + 12 + 2);
            stream.Write(label);
            stream.Write("RGB "u8);
            F32(color.R / 255f); F32(color.G / 255f); F32(color.B / 255f);
            U16(2);
        }
        U16(0xC002); U32(0);
        return stream.ToArray();
    }
}
