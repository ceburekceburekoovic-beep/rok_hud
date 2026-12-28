using RokHud.Core.Platform;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class WindowsSettingsLauncherTests
{
    [Theory]
    [InlineData("apps-startup", "ms-settings:startupapps")]
    [InlineData("system-sound", "ms-settings:sound")]
    [InlineData("gaming-mode", "ms-settings:gaming-gamemode")]
    public void CreateStartInfo_UsesOnlyTheCatalogUri(string id, string expectedUri)
    {
        var startInfo = WindowsSettingsLauncher.CreateStartInfo(id);

        Assert.Equal(expectedUri, startInfo.FileName);
        Assert.True(startInfo.UseShellExecute);
        Assert.Empty(startInfo.Arguments);
        Assert.True(string.IsNullOrEmpty(startInfo.WorkingDirectory));
    }

    [Fact]
    public void CreateStartInfo_RejectsUnknownIds()
    {
        Assert.Throws<KeyNotFoundException>(() =>
            WindowsSettingsLauncher.CreateStartInfo("ms-settings:startupapps"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateStartInfo_RejectsBlankIds(string id)
    {
        Assert.Throws<ArgumentException>(() =>
            WindowsSettingsLauncher.CreateStartInfo(id));
    }

    [Fact]
    public void LaunchById_RejectsNonWindowsPlatforms()
    {
        if (OperatingSystem.IsWindows())
            return;

        Assert.Throws<PlatformNotSupportedException>(() =>
            new WindowsSettingsLauncher().LaunchById("apps-startup"));
    }
}
