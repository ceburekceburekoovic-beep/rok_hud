using RokHud.Core;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class PlatformInfoTests
{
    [Fact]
    public void ArchitectureBaseline_IsTheFrozenV71Baseline()
    {
        Assert.Equal("v7.1", PlatformInfo.ArchitectureBaseline);
    }

    [Fact]
    public void ProductName_IsStable()
    {
        Assert.Equal("rok_hud", PlatformInfo.ProductName);
    }
}
