using System.Runtime.InteropServices;

namespace RokHud.Core.Platform;

/// <summary>
/// Reads the real Windows version through RtlGetVersion, avoiding the compatibility
/// version reported by legacy version APIs when an application has no supported-OS manifest.
/// This class only reads operating-system metadata.
/// </summary>
public static class WindowsPlatformDetector
{
    private const byte VerNtWorkstation = 1;

    public static WindowsPlatformInfo Detect()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("WindowsPlatformDetector can only run on Windows.");

        var version = new OsVersionInfoEx
        {
            Size = (uint)Marshal.SizeOf<OsVersionInfoEx>(),
            ServicePackVersion = string.Empty
        };

        var status = RtlGetVersion(ref version);
        if (status != 0)
            throw new InvalidOperationException($"RtlGetVersion failed with NTSTATUS 0x{status:X8}.");

        var isWorkstation = version.ProductType == VerNtWorkstation;
        var family = Classify((int)version.MajorVersion, (int)version.MinorVersion, (int)version.BuildNumber, isWorkstation);

        return new WindowsPlatformInfo(
            (int)version.MajorVersion,
            (int)version.MinorVersion,
            (int)version.BuildNumber,
            isWorkstation,
            family);
    }

    /// <summary>Classifies a Windows release from its NT version, build, and product type.</summary>
    public static string Classify(int major, int minor, int build, bool isWorkstation)
    {
        if (!isWorkstation)
            return "Windows Server";

        if (major == 10 && minor == 0 && build >= 22000)
            return "Windows 11";

        if (major == 10 && minor == 0 && build >= 10240)
            return "Windows 10";

        return "Windows (unsupported/unknown release)";
    }

    [DllImport("ntdll.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RtlGetVersion(ref OsVersionInfoEx version);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OsVersionInfoEx
    {
        public uint Size;
        public uint MajorVersion;
        public uint MinorVersion;
        public uint BuildNumber;
        public uint PlatformId;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string ServicePackVersion;

        public ushort ServicePackMajor;
        public ushort ServicePackMinor;
        public ushort SuiteMask;
        public byte ProductType;
        public byte Reserved;
    }
}

public sealed record WindowsPlatformInfo(
    int MajorVersion,
    int MinorVersion,
    int BuildNumber,
    bool IsWorkstation,
    string Family)
{
    public string Version => $"{MajorVersion}.{MinorVersion}.{BuildNumber}";
}
