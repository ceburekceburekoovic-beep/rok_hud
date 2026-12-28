using System.Diagnostics;
using RokHud.Core.ProcessIntelligence;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class ProcessSnapshotProviderTests
{
    [Fact]
    public void GetSnapshot_IncludesCurrentProcessAndIsSortedByMemory()
    {
        var provider = new ProcessSnapshotProvider();
        using var currentProcess = Process.GetCurrentProcess();

        var snapshot = provider.GetSnapshot();

        var currentEntry = Assert.Single(
            snapshot,
            entry => entry.Id == Environment.ProcessId);

        Assert.Equal(currentProcess.ProcessName, currentEntry.Name);
        Assert.True(currentEntry.WorkingSetBytes >= 0);
        Assert.All(
            snapshot.Zip(snapshot.Skip(1)),
            pair => Assert.True(
                pair.First.WorkingSetBytes >= pair.Second.WorkingSetBytes));
    }

    [Fact]
    public void GetSnapshot_ThrowsWhenCancellationIsAlreadyRequested()
    {
        var provider = new ProcessSnapshotProvider();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => provider.GetSnapshot(cancellation.Token));
    }
}
