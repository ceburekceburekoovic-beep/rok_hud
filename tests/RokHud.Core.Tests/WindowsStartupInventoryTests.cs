using RokHud.Core.Platform;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class WindowsStartupInventoryTests
{
    [Fact]
    public void Capture_ReturnsReadOnlyInventory_WhenRunningOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var snapshot = new WindowsStartupInventory().Capture();

        Assert.Equal(TimeSpan.Zero, snapshot.SampledAtUtc.Offset);
        Assert.NotNull(snapshot.Entries);

        Assert.All(snapshot.Entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Name));
            Assert.False(string.IsNullOrWhiteSpace(entry.Command));
            Assert.False(string.IsNullOrWhiteSpace(entry.Location));
        });

        var entries = Assert.IsAssignableFrom<IList<StartupEntry>>(snapshot.Entries);
        Assert.Throws<NotSupportedException>(() =>
            entries.Add(new StartupEntry(
                "fake", "not executed", StartupEntrySource.RegistryRun,
                StartupEntryScope.CurrentUser, "test", StartupRegistryView.Default)));
    }

    [Fact]
    public void Capture_RejectsNonWindowsPlatforms()
    {
        if (OperatingSystem.IsWindows())
            return;

        Assert.Throws<PlatformNotSupportedException>(() =>
            new WindowsStartupInventory().Capture());
    }
}
