namespace RokHud.Core.Platform;

/// <summary>A point-in-time, read-only view of machine resource counters.</summary>
/// <param name="AvailableLogicalProcessorCount">
/// Logical processors available to this process, as reported by Environment.ProcessorCount.
/// This may be lower than the machine-wide count when process affinity is restricted.
/// </param>
public sealed record SystemResourceSnapshot(
    DateTimeOffset SampledAtUtc,
    int AvailableLogicalProcessorCount,
    double? CpuUsagePercent,
    ulong TotalPhysicalMemoryBytes,
    ulong AvailablePhysicalMemoryBytes,
    bool DriveInventoryAvailable,
    IReadOnlyList<DriveResourceInfo> Drives,
    IReadOnlyList<NetworkAdapterResourceInfo> NetworkAdapters,
    bool NetworkStatisticsAvailable);

public sealed record DriveResourceInfo(
    string Name,
    string Format,
    long TotalBytes,
    long AvailableFreeBytes);

public sealed record NetworkAdapterResourceInfo(
    string Name,
    string Description,
    string InterfaceType,
    string OperationalStatus,
    long BytesReceived,
    long BytesSent);
