namespace RokHud.Core.ProcessIntelligence;

public interface IProcessSnapshotProvider
{
    IReadOnlyList<ProcessSnapshotEntry> GetSnapshot(
        CancellationToken cancellationToken = default);
}
