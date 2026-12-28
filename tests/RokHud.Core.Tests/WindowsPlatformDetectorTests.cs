using RokHud.Core.Platform;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class WindowsPlatformDetectorTests
{
    [Fact]
    public void Detect_ReadsNativeWindowsVersion_WhenRunningOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var detected = WindowsPlatformDetector.Detect();

        Assert.Equal(10, detected.MajorVersion);
        Assert.Equal(0, detected.MinorVersion);
        Assert.True(detected.BuildNumber >= 10240);

        var expectedFamily = !detected.IsWorkstation
            ? "Windows Server"
            : detected.BuildNumber >= 22000
                ? "Windows 11"
                : "Windows 10";
        Assert.Equal(expectedFamily, detected.Family);
    }

    [Theory]
    [InlineData(10, 0, 19045, true, "Windows 10")]
    [InlineData(10, 0, 22000, true, "Windows 11")]
    [InlineData(10, 0, 22631, true, "Windows 11")]
    [InlineData(10, 0, 26100, true, "Windows 11")]
    [InlineData(10, 0, 20348, false, "Windows Server")]
    [InlineData(6, 3, 9600, true, "Windows (unsupported/unknown release)")]
    public void Classify_UsesBuildAndProductType(
        int major,
        int minor,
        int build,
        bool isWorkstation,
        string expected)
    {
        Assert.Equal(expected, WindowsPlatformDetector.Classify(major, minor, build, isWorkstation));
    }
}
