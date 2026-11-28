using System.Runtime.InteropServices;
using System.Windows;
using Ars.Core;

namespace Ars;

public partial class MainWindow
{
    const int InputMessage = 0x00FF;
    const uint RawInputData = 0x10000003, KeyboardType = 1;
    const uint InputSink = 0x00000100, RemoveInput = 0x00000001;
    const ushort RawKeyBreak = 0x01, ExtendedKey = 0x02;
    const ushort AltKey = 0x12, LeftAltKey = 0xA4;
    const int ShiftKey = 0x10, ControlKey = 0x11, LeftWindowsKey = 0x5B, RightWindowsKey = 0x5C, RightAltKey = 0xA5;
    const int LeftMouseButton = 0x01, RightMouseButton = 0x02, MiddleMouseButton = 0x04;
    readonly AltTap altTap = new();
    bool altInputRegistered;
    IntPtr tapWindow;
    static readonly uint HeaderSize = (uint)Marshal.SizeOf<RawInputHeader>();
    static readonly uint PacketSize = (uint)Marshal.SizeOf<RawKeyboardInput>();

    void RegisterAltInput(bool reportErrors)
    {
        var device = KeyboardDevice(InputSink, handle);
        altInputRegistered = RegisterRawInputDevices(in device, 1, (uint)Marshal.SizeOf<RawInputDevice>());
        if (!altInputRegistered && reportErrors) Tell("Alt shortcut unavailable. Choose another shortcut in Window → Shortcuts.");
    }

    void UnregisterAltInput()
    {
        if (!altInputRegistered) return;
        var device = KeyboardDevice(RemoveInput, IntPtr.Zero);
        RegisterRawInputDevices(in device, 1, (uint)Marshal.SizeOf<RawInputDevice>());
        altInputRegistered = false;
        altTap.Release();
        tapWindow = IntPtr.Zero;
    }

    static RawInputDevice KeyboardDevice(uint flags, IntPtr target) =>
        new() { UsagePage = 1, Usage = 6, Flags = flags, Target = target };

    void HandleAltInput(IntPtr input)
    {
        uint size = PacketSize;
        uint bytes = GetRawInputData(input, RawInputData, out var packet, ref size, HeaderSize);
        if (bytes < HeaderSize + 16 || bytes > PacketSize || packet.Header.Type != KeyboardType || packet.VirtualKey == 0xFF) return;
        bool released = (packet.Flags & RawKeyBreak) != 0;
        bool leftAlt = packet.VirtualKey == LeftAltKey ||
            (packet.VirtualKey == AltKey && (packet.Flags & ExtendedKey) == 0);
        if (!leftAlt)
        {
            if (!released) altTap.OtherKeyPressed();
            return;
        }

        if (!released)
        {
            if (tapWindow == IntPtr.Zero)
            {
                tapWindow = GetForegroundWindow();
                bool eligible = tapWindow != IntPtr.Zero && !OtherModifiersDown() &&
                    TryGetSamplePoint(out Point point) && canvas.Hit(point) != null;
                altTap.Press(eligible);
            }
            return;
        }

        bool sample = altTap.Release() && tapWindow == GetForegroundWindow() && !OtherModifiersDown();
        tapWindow = IntPtr.Zero;
        if (sample && TryGetSamplePoint(out Point target) && canvas.Hit(target) != null)
            Dispatcher.BeginInvoke(new Action(async () => await Pick(target)));
    }

    // Raw input observes the tap without consuming Windows or Photoshop shortcuts.
    static bool OtherModifiersDown() => IsDown(ShiftKey) || IsDown(ControlKey) || IsDown(LeftWindowsKey) ||
        IsDown(RightWindowsKey) || IsDown(RightAltKey) || IsDown(LeftMouseButton) ||
        IsDown(RightMouseButton) || IsDown(MiddleMouseButton);

    static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    [StructLayout(LayoutKind.Sequential)]
    struct RawInputDevice { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

    [StructLayout(LayoutKind.Sequential)]
    struct RawInputHeader { public uint Type, Size; public IntPtr Device, WParam; }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    struct RawKeyboardInput
    {
        public RawInputHeader Header;
        public ushort MakeCode, Flags, Reserved, VirtualKey;
        public uint Message, ExtraInformation;
    }

    [DllImport("user32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool RegisterRawInputDevices(in RawInputDevice devices, uint count, uint deviceSize);

    [DllImport("user32", SetLastError = true)]
    static extern uint GetRawInputData(IntPtr input, uint command, out RawKeyboardInput data, ref uint size, uint headerSize);

    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern short GetAsyncKeyState(int virtualKey);
}
