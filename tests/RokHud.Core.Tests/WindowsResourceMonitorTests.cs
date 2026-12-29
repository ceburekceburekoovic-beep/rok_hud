using RokHud.Core.Platform;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class WindowsResourceMonitorTests
{
    [Fact]
    public void CalculateCpuUsagePercent_ReturnsBusyPercentage()
    {
        var usage = WindowsResourceMonitor.CalculateCpuUsagePercent(
            previousIdle: 100,
            previousKernel: 200,
            previousUser: 100,
            currentIdle: 150,
            currentKernel: 250,
            currentUser: 150);

        Assert.Equal(50d, usage);
    }

    [Fact]
    public void CalculateCpuUsagePercent_ReturnsNullForFirstOrInvalidDelta()
    {
        Assert.Null(WindowsResourceMonitor.CalculateCpuUsagePercent(
            10, 20, 30,
            10, 20, 30));

        Assert.Null(WindowsResourceMonitor.CalculateCpuUsagePercent(
            10, 20, 30,
            9, 21, 31));

        Assert.Null(WindowsResourceMonitor.CalculateCpuUsagePercent(
            10, 20, 30,
            25, 21, 31));
    }

    [Fact]
    public void CalculateCpuUsagePercent_RejectsCounterOverflow()
    {
        Assert.Null(WindowsResourceMonitor.CalculateCpuUsagePercent(
            0, 0, 0,
            0, ulong.MaxValue, 1));
    }

    [Fact]
    public void Capture_ReturnsReadOnlyMachineInventory_WhenRunningOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var monitor = new WindowsResourceMonitor();
        var snapshot = monitor.Capture();

        Assert.True(snapshot.SampledAtUtc.Offset == TimeSpan.Zero);
        Assert.True(snapshot.AvailableLogicalProcessorCount > 0);
        Assert.True(snapshot.TotalPhysicalMemoryBytes > 0);
        Assert.True(snapshot.AvailablePhysicalMemoryBytes <= snapshot.TotalPhysicalMemoryBytes);
        Assert.True(snapshot.DriveInventoryAvailable);

        Assert.All(snapshot.Drives, drive =>
        {
            Assert.False(string.IsNullOrWhiteSpace(drive.Name));
            Assert.True(drive.TotalBytes > 0);
            Assert.InRange(drive.AvailableFreeBytes, 0, drive.TotalBytes);
        });

        Assert.All(snapshot.NetworkAdapters, adapter =>
        {
            Assert.False(string.IsNullOrWhiteSpace(adapter.Name));
            Assert.True(adapter.BytesReceived >= 0);
            Assert.True(adapter.BytesSent >= 0);
        });

        if (snapshot.CpuUsagePercent is { } cpu)
            Assert.InRange(cpu, 0d, 100d);

        var driveView = Assert.IsAssignableFrom<IList<DriveResourceInfo>>(snapshot.Drives);
        Assert.Throws<NotSupportedException>(() =>
            driveView.Add(new DriveResourceInfo("fake", "fake", 1, 0)));

        var networkView = Assert.IsAssignableFrom<IList<NetworkAdapterResourceInfo>>(snapshot.NetworkAdapters);
        Assert.Throws<NotSupportedException>(() =>
            networkView.Add(new NetworkAdapterResourceInfo("fake", "fake", "fake", "fake", 0, 0)));
    }

    [Fact]
    public void Capture_ProducesCpuUsageAfterTwoSamples_WhenRunningOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var monitor = new WindowsResourceMonitor();

        var first = monitor.Capture();
        Assert.Null(first.CpuUsagePercent);

        Thread.Sleep(TimeSpan.FromMilliseconds(300));

        var second = monitor.Capture();
        Assert.NotNull(second.CpuUsagePercent);
        Assert.InRange(second.CpuUsagePercent!.Value, 0d, 100d);
        Assert.True(second.SampledAtUtc > first.SampledAtUtc);
    }

    [Fact]
    public void Capture_RejectsNonWindowsPlatforms()
    {
        if (OperatingSystem.IsWindows())
            return;

        Assert.Throws<PlatformNotSupportedException>(() =>
            new WindowsResourceMonitor().Capture());
    }
}
