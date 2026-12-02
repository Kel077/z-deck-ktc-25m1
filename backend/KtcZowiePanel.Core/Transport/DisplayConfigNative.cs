using System.Runtime.InteropServices;

namespace KtcZowiePanel.Core.Transport;

internal static class DisplayConfigNative
{
    // The named fields are the display arm of the DEVMODEW union (wingdi.h).
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    internal struct DeviceMode
    {
        [FieldOffset(68)] internal ushort Size;
        [FieldOffset(168)] internal uint BitsPerPixel;
        [FieldOffset(172)] internal uint Width;
        [FieldOffset(176)] internal uint Height;
        [FieldOffset(184)] internal uint Frequency;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Luid { internal uint Low; internal int High; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rational
    {
        internal uint Numerator, Denominator;
        internal readonly double Hertz => Denominator == 0 ? 0 : (double)Numerator / Denominator;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Source
    {
        internal Luid Adapter;
        internal uint Id, ModeIndex, Status;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Target
    {
        internal Luid Adapter;
        internal uint Id, ModeIndex;
        internal int OutputTechnology;
        internal uint Rotation, Scaling;
        internal Rational RefreshRate;
        internal uint ScanlineOrdering;
        internal int Available;
        internal uint Status;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct DisplayPath
    {
        internal Source Source;
        internal Target Target;
        internal uint Flags;
    }

    // DISPLAYCONFIG_MODE_INFO has a 48-byte union starting at offset 16.
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal struct ModeInfo
    {
        [FieldOffset(0)] internal uint Type;
        [FieldOffset(4)] internal uint Id;
        [FieldOffset(8)] internal Luid Adapter;
        [FieldOffset(16)] internal ulong PixelRate;
        [FieldOffset(16)] internal uint SourceWidth;
        [FieldOffset(20)] internal uint SourceHeight;
        [FieldOffset(24)] internal Rational HSyncFrequency;
        [FieldOffset(32)] internal Rational VSyncFrequency;
        [FieldOffset(40)] internal uint ActiveWidth;
        [FieldOffset(44)] internal uint ActiveHeight;
        [FieldOffset(48)] internal uint TotalWidth;
        [FieldOffset(52)] internal uint TotalHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Header
    {
        internal uint Type, Size;
        internal Luid Adapter;
        internal uint Id;
        internal static Header For<T>(uint type, Luid adapter, uint id) where T : struct =>
            new() { Type = type, Size = (uint)Marshal.SizeOf<T>(), Adapter = adapter, Id = id };
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct SourceName
    {
        internal Header Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct TargetName
    {
        internal Header Header;
        internal uint Flags;
        internal int OutputTechnology;
        internal ushort ManufacturerId, ProductCode;
        internal uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] internal string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DevicePath;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct AdvancedColor
    {
        internal Header Header;
        internal uint Flags, Encoding, BitsPerChannel;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct AdvancedColor2
    {
        internal Header Header;
        internal uint Flags, Encoding, BitsPerChannel, ActiveColorMode;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct SdrWhiteLevel
    {
        internal Header Header;
        internal uint SdrWhiteLevelRaw;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern bool EnumDisplaySettingsEx(string device, int mode, ref DeviceMode settings, uint flags);
    [DllImport("user32.dll")]
    internal static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")]
    internal static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths,
        ref uint modeCount, [Out] ModeInfo[] modes, nint topology);
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int DisplayConfigGetDeviceInfo(ref SourceName data);
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int DisplayConfigGetDeviceInfo(ref TargetName data);
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int DisplayConfigGetDeviceInfo(ref AdvancedColor data);
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int DisplayConfigGetDeviceInfo(ref AdvancedColor2 data);
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int DisplayConfigGetDeviceInfo(ref SdrWhiteLevel data);
}
