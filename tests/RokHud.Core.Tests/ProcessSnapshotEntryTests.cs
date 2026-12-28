using RokHud.Core.ProcessIntelligence;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class ProcessSnapshotEntryTests
{
    [Theory]
    [InlineData(0L, 0d)]
    [InlineData(1_048_576L, 1d)]
    [InlineData(2_621_440L, 2.5d)]
    public void MemoryMiB_ConvertsWorkingSetBytesToMiB(long bytes, double expected)
    {
        var entry = new ProcessSnapshotEntry(42, "example", bytes);

        Assert.Equal(expected, entry.MemoryMiB, precision: 6);
    }
}
