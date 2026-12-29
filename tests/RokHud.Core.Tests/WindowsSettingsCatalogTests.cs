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
            Assert.True(link.MinimumBuild is null || link.MinimumBuild.Value >= 10240);
        });
    }


    [Fact]
    public void Catalog_UsesOnlyMicrosoftDocumentedSettingsUris()
    {
        var documentedUris = new HashSet<string>(StringComparer.Ordinal)
        {
            "ms-settings:sound",
            "ms-settings:notifications",
            "ms-settings:quiethours",
            "ms-settings:powersleep",
            "ms-settings:storagesense",
            "ms-settings:about",
            "ms-settings:multitasking",
            "ms-settings:crossdevice",
            "ms-settings:activation",
            "ms-settings:appsfeatures",
            "ms-settings:defaultapps",
            "ms-settings:startupapps",
            "ms-settings:optionalfeatures",
            "ms-settings:signinoptions",
            "ms-settings:otherusers",
            "ms-settings:workplace",
            "ms-settings:network-status",
            "ms-settings:network-advancedsettings",
            "ms-settings:network-wifi",
            "ms-settings:network-ethernet",
            "ms-settings:network-vpn",
            "ms-settings:network-proxy",
            "ms-settings:gaming-gamemode",
            "ms-settings:gaming-gamebar",
            "ms-settings:gaming-gamedvr",
            "ms-settings:privacy-location",
            "ms-settings:privacy-webcam",
            "ms-settings:privacy-microphone",
            "ms-settings:privacy-feedback",
            "ms-settings:windowsupdate",
            "ms-settings:delivery-optimization",
            "ms-settings:recovery",
            "ms-settings:troubleshoot",
            "ms-settings:windowsdefender"
        };

        Assert.All(WindowsSettingsCatalog.All, link =>
            Assert.Contains(link.Uri, documentedUris));
    }

    [Fact]
    public void Catalog_CannotBeMutatedByConsumers()
    {
        var mutableView = Assert.IsAssignableFrom<IList<WindowsSettingsLink>>(WindowsSettingsCatalog.All);

        Assert.Throws<NotSupportedException>(() =>
            mutableView.Add(new WindowsSettingsLink(
                "injected",
                "Injected",
                "Must not be added by consumers.",
                WindowsSettingsCategory.System,
                "ms-settings:evil")));

        Assert.Null(WindowsSettingsCatalog.FindById("injected"));
    }

    [Fact]
    public void FindById_ReturnsKnownLinkAndRejectsUnknownInput()
    {
        var startup = WindowsSettingsCatalog.FindById("apps-startup");

        Assert.NotNull(startup);
        Assert.Equal("ms-settings:startupapps", startup.Uri);
        Assert.Equal("ms-settings:gaming-gamedvr", WindowsSettingsCatalog.FindById("gaming-recording")?.Uri);
        Assert.Equal("ms-settings:gaming-gamebar", WindowsSettingsCatalog.FindById("gaming-gamebar")?.Uri);
        Assert.Equal("ms-settings:crossdevice", WindowsSettingsCatalog.FindById("system-shared-experiences")?.Uri);
        Assert.Equal("ms-settings:activation", WindowsSettingsCatalog.FindById("system-activation")?.Uri);
        Assert.Equal("ms-settings:multitasking", WindowsSettingsCatalog.FindById("system-multitasking")?.Uri);
        Assert.Equal("ms-settings:privacy-feedback", WindowsSettingsCatalog.FindById("privacy-diagnostics")?.Uri);
        Assert.Equal("ms-settings:network-advancedsettings", WindowsSettingsCatalog.FindById("network-advanced")?.Uri);
        Assert.Equal("ms-settings:appsfeatures", WindowsSettingsCatalog.FindById("apps-background-permissions")?.Uri);
        Assert.Null(WindowsSettingsCatalog.FindById("ms-settings:evil"));
    }

    [Fact]
    public void VisualAppearanceDoesNotBecomeASeparateOptimizeSettingsCategory()
    {
        Assert.DoesNotContain(WindowsSettingsCatalog.All, link =>
            link.Id.Contains("wallpaper", StringComparison.OrdinalIgnoreCase) ||
            link.Id.Contains("theme", StringComparison.OrdinalIgnoreCase) ||
            link.Id.Contains("cursor", StringComparison.OrdinalIgnoreCase) ||
            link.Id.Contains("display", StringComparison.OrdinalIgnoreCase) ||
            link.Id.Contains("visual-effect", StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(WindowsSettingsCatalog.All, link =>
            link.Uri == "ms-settings:privacy-backgroundapps" ||
            link.Uri == "ms-settings:gaming-captures");
    }
}
