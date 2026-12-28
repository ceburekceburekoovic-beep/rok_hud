using RokHud.Core.ProcessIntelligence;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class ProcessCpuUsageTrackerTests
{
    [Fact]
    public void Update_ReturnsNullForFirstSample()
    {
        var tracker = new ProcessCpuUsageTracker();

        Assert.Null(tracker.Update(42, 100, 0, 1000, 1000, 4));
    }

    [Fact]
    public void Update_CalculatesCpuPercentageAcrossLogicalProcessors()
    {
        var tracker = new ProcessCpuUsageTracker();
        tracker.Update(42, 100, 0, 1000, 1000, 2);

        var result = tracker.Update(
            42, 100, TimeSpan.FromMilliseconds(500).Ticks, 2000, 1000, 2);

        Assert.Equal(25d, result!.Value, precision: 6);
    }

    [Fact]
    public void Update_ResetsBaselineWhenProcessIdIsReused()
    {
        var tracker = new ProcessCpuUsageTracker();
        tracker.Update(42, 100, TimeSpan.FromSeconds(4).Ticks, 1000, 1000, 4);

        var result = tracker.Update(
            42, 200, TimeSpan.FromSeconds(1).Ticks, 2000, 1000, 4);

        Assert.Null(result);
    }

    [Fact]
    public void Update_ClampsCpuUsageToOneHundredPercent()
    {
        var tracker = new ProcessCpuUsageTracker();
        tracker.Update(42, 100, 0, 1000, 1000, 1);

        var result = tracker.Update(
            42, 100, TimeSpan.FromSeconds(3).Ticks, 2000, 1000, 1);

        Assert.Equal(100d, result!.Value);
    }

    [Fact]
    public void RemoveExitedProcesses_DropsOldBaselines()
    {
        var tracker = new ProcessCpuUsageTracker();
        tracker.Update(42, 100, 0, 1000, 1000, 2);
        tracker.RemoveExitedProcesses(new HashSet<int>());

        Assert.Null(tracker.Update(
            42, 100, TimeSpan.FromSeconds(1).Ticks, 2000, 1000, 2));
    }

    [Fact]
    public void Update_RejectsInvalidProcessId()
    {
        var tracker = new ProcessCpuUsageTracker();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => tracker.Update(0, 100, 0, 1000, 1000, 4));
    }

    [Fact]
    public void Update_RejectsNegativeProcessStartTime()
    {
        var tracker = new ProcessCpuUsageTracker();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => tracker.Update(42, -1, 0, 1000, 1000, 4));
    }

    [Fact]
    public void Update_RejectsNegativeProcessorTime()
    {
        var tracker = new ProcessCpuUsageTracker();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => tracker.Update(42, 100, -1, 1000, 1000, 4));
    }

    [Fact]
    public void Update_RejectsNonPositiveTimestampFrequency()
    {
        var tracker = new ProcessCpuUsageTracker();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => tracker.Update(42, 100, 0, 1000, 0, 4));
    }

    [Fact]
    public void Update_RejectsNonPositiveLogicalProcessorCount()
    {
        var tracker = new ProcessCpuUsageTracker();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => tracker.Update(42, 100, 0, 1000, 1000, 0));
    }
}
