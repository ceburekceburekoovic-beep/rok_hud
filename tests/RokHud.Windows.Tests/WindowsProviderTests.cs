using RokHud.Windows.Appearance;
using RokHud.Windows.Power;
using Xunit;

namespace RokHud.Windows.Tests;

public sealed class WindowsProviderTests
{
    [Fact]
    public void GetPowerPlans_ReturnsUniquePlansAndExactlyOneActivePlan()
    {
        var provider = new PowerPlanProvider();

        var plans = provider.GetPowerPlans();

        Assert.NotEmpty(plans);
        Assert.Equal(plans.Count, plans.Select(plan => plan.Id).Distinct().Count());
        Assert.Single(plans, plan => plan.IsActive);
    }

    [Fact]
    public void SetActive_RejectsUnknownPlanWithoutChangingPowerSettings()
    {
        var provider = new PowerPlanProvider();
        var before = Assert.Single(provider.GetPowerPlans(), plan => plan.IsActive);

        Assert.Throws<InvalidOperationException>(
            () => provider.SetActive(Guid.Empty));

        var after = Assert.Single(provider.GetPowerPlans(), plan => plan.IsActive);
        Assert.Equal(before.Id, after.Id);
    }

    [Fact]
    public void GetCurrentWallpaper_ReturnsPathOrNull()
    {
        var provider = new WallpaperProvider();

        var wallpaper = provider.GetCurrentWallpaper();

        Assert.True(wallpaper is null || !string.IsNullOrWhiteSpace(wallpaper));
    }

    [Fact]
    public void SetWallpaper_RejectsMissingFileBeforeChangingDesktop()
    {
        var provider = new WallpaperProvider();
        var before = provider.GetCurrentWallpaper();
        var missingPath = Path.Combine(
            Path.GetTempPath(),
            $"rok-hud-missing-{Guid.NewGuid():N}.jpg");

        Assert.Throws<FileNotFoundException>(
            () => provider.SetWallpaper(missingPath));

        Assert.Equal(before, provider.GetCurrentWallpaper());
    }

    [Fact]
    public void SetWallpaper_RejectsUnsupportedExtension()
    {
        var provider = new WallpaperProvider();
        var path = Path.Combine(
            Path.GetTempPath(),
            $"rok-hud-test-{Guid.NewGuid():N}.txt");

        try
        {
            File.WriteAllText(path, "not an image");

            Assert.Throws<ArgumentException>(
                () => provider.SetWallpaper(path));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }
}
