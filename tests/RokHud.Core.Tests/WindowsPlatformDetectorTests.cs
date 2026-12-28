using RokHud.Core.Platform;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class WindowsPlatformDetectorTests
{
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
