using Microsoft.Win32;
using RokHud.Windows.Startup;
using Xunit;

namespace RokHud.Windows.Tests;

public sealed class StartupItemProviderTests
{
    [Fact]
    public void GetItems_ReturnsEnabledAndDisabledEntries()
    {
        var (runPath, disabledPath) = CreatePaths();
        try
        {
            using (var run = Registry.CurrentUser.CreateSubKey(runPath))
                run.SetValue("EnabledApp", "app.exe --start", RegistryValueKind.String);
            using (var disabled = Registry.CurrentUser.CreateSubKey(disabledPath))
                disabled.SetValue("DisabledApp", "other.exe", RegistryValueKind.String);

            var items = new StartupItemProvider(runPath, disabledPath).GetItems();

            Assert.Contains(items, item => item.Name == "EnabledApp" && item.IsEnabled);
            Assert.Contains(items, item => item.Name == "DisabledApp" && !item.IsEnabled);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(runPath, throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree(disabledPath, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void SetEnabled_FalseMovesValueToDisabledStoreAndPreservesKind()
    {
        var (runPath, disabledPath) = CreatePaths();
        try
        {
            using (var run = Registry.CurrentUser.CreateSubKey(runPath))
                run.SetValue("TestApp", "%LOCALAPPDATA%\\test.exe", RegistryValueKind.ExpandString);

            new StartupItemProvider(runPath, disabledPath).SetEnabled("TestApp", false);

            using var source = Registry.CurrentUser.OpenSubKey(runPath);
            using var backup = Registry.CurrentUser.OpenSubKey(disabledPath);
            Assert.Null(source?.GetValue("TestApp"));
            Assert.Equal("%LOCALAPPDATA%\\test.exe", backup?.GetValue("TestApp", null, RegistryValueOptions.DoNotExpandEnvironmentNames));
            Assert.Equal(RegistryValueKind.ExpandString, backup!.GetValueKind("TestApp"));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(runPath, throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree(disabledPath, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void SetEnabled_TrueRestoresDisabledValue()
    {
        var (runPath, disabledPath) = CreatePaths();
        try
        {
            using (var disabled = Registry.CurrentUser.CreateSubKey(disabledPath))
                disabled.SetValue("TestApp", "test.exe", RegistryValueKind.String);

            new StartupItemProvider(runPath, disabledPath).SetEnabled("TestApp", true);

            using var source = Registry.CurrentUser.OpenSubKey(runPath);
            using var backup = Registry.CurrentUser.OpenSubKey(disabledPath);
            Assert.Equal("test.exe", source?.GetValue("TestApp"));
            Assert.Null(backup?.GetValue("TestApp"));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(runPath, throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree(disabledPath, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void SetEnabled_RejectsMissingEntry()
    {
        var (runPath, disabledPath) = CreatePaths();
        try
        {
            using (Registry.CurrentUser.CreateSubKey(runPath)) { }
            var provider = new StartupItemProvider(runPath, disabledPath);

            Assert.Throws<InvalidOperationException>(() => provider.SetEnabled("Missing", false));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(runPath, throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree(disabledPath, throwOnMissingSubKey: false);
        }
    }

    private static (string Run, string Disabled) CreatePaths()
    {
        var id = Guid.NewGuid().ToString("N");
        return ($"Software\\ROKHUD.Tests\\{id}\\Run", $"Software\\ROKHUD.Tests\\{id}\\Disabled");
    }
}