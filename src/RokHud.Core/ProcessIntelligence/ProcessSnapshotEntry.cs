namespace RokHud.Core.ProcessIntelligence;

public sealed record ProcessSnapshotEntry(
    int Id,
    string Name,
    long WorkingSetBytes)
{
    public double MemoryMb => WorkingSetBytes / 1024d / 1024d;
}
