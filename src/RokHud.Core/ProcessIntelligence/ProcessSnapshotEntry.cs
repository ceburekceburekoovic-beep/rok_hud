namespace RokHud.Core.ProcessIntelligence;

public sealed record ProcessSnapshotEntry(
    int Id,
    string Name,
    long WorkingSetBytes,
    double? CpuPercent = null)
{
    public double MemoryMiB => WorkingSetBytes / 1024d / 1024d;
}
