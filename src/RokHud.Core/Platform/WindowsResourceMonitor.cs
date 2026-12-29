using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace RokHud.Core.Platform;

/// <summary>
/// Captures read-only CPU, memory, drive, and network counters from the local Windows
/// installation. It never requests elevation and never changes system state.
/// </summary>
public sealed class WindowsResourceMonitor
{
    private readonly object _cpuGate = new();
    private CpuTimes? _previousCpuTimes;

    public SystemResourceSnapshot Capture()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("WindowsResourceMonitor is available only on Windows.");

        var memory = ReadMemoryStatus();
        var cpuUsage = ReadCpuUsage();
        var (drives, driveInventoryAvailable) = ReadDrives();
        var (networkAdapters, networkAvailable) = ReadNetworkAdapters();

        return new SystemResourceSnapshot(
            DateTimeOffset.UtcNow,
            Environment.ProcessorCount,
            cpuUsage,
            memory.TotalPhysical,
            memory.AvailablePhysical,
            driveInventoryAvailable,
            drives,
            networkAdapters,
            networkAvailable);
    }

    /// <summary>
    /// Calculates busy CPU percentage from two GetSystemTimes samples.
    /// Kernel time includes idle time, as defined by the Windows API.
    /// On systems with more than 64 logical processors, GetSystemTimes reports
    /// the primary processor group only.
    /// Returns null for a first/invalid sample or a counter reset.
    /// </summary>
    public static double? CalculateCpuUsagePercent(
        ulong previousIdle,
        ulong previousKernel,
        ulong previousUser,
        ulong currentIdle,
        ulong currentKernel,
        ulong currentUser)
    {
        if (currentIdle < previousIdle ||
            currentKernel < previousKernel ||
            currentUser < previousUser)
            return null;

        var idleDelta = currentIdle - previousIdle;
        var kernelDelta = currentKernel - previousKernel;
        var userDelta = currentUser - previousUser;

        if (ulong.MaxValue - kernelDelta < userDelta)
            return null;

        var totalDelta = kernelDelta + userDelta;
        if (totalDelta == 0 || idleDelta > totalDelta)
            return null;

        var busyDelta = totalDelta - idleDelta;
        return Math.Clamp((double)busyDelta / totalDelta * 100d, 0d, 100d);
    }

    private double? ReadCpuUsage()
    {
        lock (_cpuGate)
        {
            if (!GetSystemTimes(out var idle, out var kernel, out var user))
            {
                _previousCpuTimes = null;
                return null;
            }

            var current = new CpuTimes(idle.ToUInt64(), kernel.ToUInt64(), user.ToUInt64());
            var previous = _previousCpuTimes;
            _previousCpuTimes = current;

            if (previous is null)
                return null;

            return CalculateCpuUsagePercent(
                previous.Idle,
                previous.Kernel,
                previous.User,
                current.Idle,
                current.Kernel,
                current.User);
        }
    }

    private static MemoryStatusEx ReadMemoryStatus()
    {
        var status = new MemoryStatusEx
        {
            Length = (uint)Marshal.SizeOf<MemoryStatusEx>()
        };

        if (!GlobalMemoryStatusEx(ref status))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GlobalMemoryStatusEx failed.");

        return status;
    }

    private static (IReadOnlyList<DriveResourceInfo> Drives, bool Available) ReadDrives()
    {
        DriveInfo[] systemDrives;
        try
        {
            systemDrives = DriveInfo.GetDrives();
        }
        catch (IOException)
        {
            return (Array.Empty<DriveResourceInfo>(), false);
        }
        catch (UnauthorizedAccessException)
        {
            return (Array.Empty<DriveResourceInfo>(), false);
        }

        var drives = new List<DriveResourceInfo>();

        foreach (var drive in systemDrives)
        {
            try
            {
                if (!drive.IsReady)
                    continue;

                var total = drive.TotalSize;
                var available = drive.AvailableFreeSpace;
                if (total <= 0 || available < 0 || available > total)
                    continue;

                drives.Add(new DriveResourceInfo(
                    drive.Name,
                    drive.DriveFormat,
                    total,
                    available));
            }
            catch (IOException)
            {
                // A drive can become unavailable between enumeration and inspection.
            }
            catch (UnauthorizedAccessException)
            {
                // Keep inaccessible volumes out of the unprivileged inventory.
            }
        }

        return (Array.AsReadOnly(drives.ToArray()), true);
    }

    private static (IReadOnlyList<NetworkAdapterResourceInfo> Adapters, bool Available)
        ReadNetworkAdapters()
    {
        try
        {
            var adapters = new List<NetworkAdapterResourceInfo>();
            var candidateAdapters = 0;

            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;

                candidateAdapters++;

                try
                {
                    var statistics = adapter.GetIPStatistics();
                    adapters.Add(new NetworkAdapterResourceInfo(
                        adapter.Name,
                        adapter.Description,
                        adapter.NetworkInterfaceType.ToString(),
                        adapter.OperationalStatus.ToString(),
                        statistics.BytesReceived,
                        statistics.BytesSent));
                }
                catch (NetworkInformationException)
                {
                    // One adapter failing must not hide counters from other adapters.
                }
                catch (PlatformNotSupportedException)
                {
                    // Some adapters do not expose IP counters through this API.
                }
            }

            var statisticsAvailable = candidateAdapters == 0 || adapters.Count > 0;
            return (Array.AsReadOnly(adapters.ToArray()), statisticsAvailable);
        }
        catch (NetworkInformationException)
        {
            return (Array.Empty<NetworkAdapterResourceInfo>(), false);
        }
        catch (PlatformNotSupportedException)
        {
            return (Array.Empty<NetworkAdapterResourceInfo>(), false);
        }
    }

    private sealed record CpuTimes(ulong Idle, ulong Kernel, ulong User);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;

        public readonly ulong ToUInt64() => ((ulong)High << 32) | Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(
        out FileTime idleTime,
        out FileTime kernelTime,
        out FileTime userTime);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
