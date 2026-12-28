using RokHud.Core.Platform;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class WindowsSettingsCatalogTests
{
    [Fact]
    public void Catalog_HasUniqueIdsAndOnlyFixedMsSettingsUris()
    {
        Assert.Equal(WindowsSettingsCatalog.All.Count,
            WindowsSettingsCatalog.All.Select(link => link.Id).Distinct(StringComparer.Ordinal).Count());

        Assert.All(WindowsSettingsCatalog.All, link =>
        {
            Assert.False(string.IsNullOrWhiteSpace(link.Title));
            Assert.StartsWith("ms-settings:", link.Uri, StringComparison.Ordinal);
            Assert.DoesNotContain(" ", link.Uri);
            Assert.True(link.MinimumBuild >= 10240);
        });
    }

    [Fact]
    public void FindById_ReturnsKnownLinkAndRejectsUnknownInput()
    {
        var startup = WindowsSettingsCatalog.FindById("apps-startup");

        Assert.NotNull(startup);
        Assert.Equal("ms-settings:startupapps", startup.Uri);
        Assert.Null(WindowsSettingsCatalog.FindById("ms-settings:evil"));
    }

    [Fact]
    public void VisualAppearanceDoesNotBecomeASeparateOptimizeSettingsCategory()
    {
        Assert.DoesNotContain(WindowsSettingsCatalog.All, link =>
            link.Id.Contains("wallpaper", StringComparison.OrdinalIgnoreCase) ||
            link.Id.Contains("theme", StringComparison.OrdinalIgnoreCase) ||
            link.Id.Contains("cursor", StringComparison.OrdinalIgnoreCase));
    }
}
