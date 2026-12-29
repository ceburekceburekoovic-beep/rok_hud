using Microsoft.Win32;

namespace RokHud.Windows.Startup;

/// <summary>
/// Manages only the current user's classic Run entries.
/// Disabled values are preserved under a separate ROK HUD registry key.
/// Machine-wide and RunOnce entries are intentionally out of scope.
/// </summary>
public sealed class StartupItemProvider
{
    private const string DefaultRunKey =
        @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string DefaultDisabledKey =
        @"Software\ROK HUD\DisabledStartup\Run";

    private readonly string _runKeyPath;
    private readonly string _disabledKeyPath;

    public StartupItemProvider()
        : this(DefaultRunKey, DefaultDisabledKey)
    {
    }

    public StartupItemProvider(string runKeyPath, string disabledKeyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runKeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(disabledKeyPath);

        _runKeyPath = runKeyPath;
        _disabledKeyPath = disabledKeyPath;
    }

    public IReadOnlyList<StartupItemInfo> GetItems()
    {
        using var runKey = Registry.CurrentUser.OpenSubKey(_runKeyPath, writable: false);
        using var disabledKey = Registry.CurrentUser.OpenSubKey(_disabledKeyPath, writable: false);

        var items = new List<StartupItemInfo>();

        if (runKey is not null)
        {
            foreach (var name in runKey.GetValueNames())
            {
                var value = runKey.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value is not null)
                    items.Add(new StartupItemInfo(name, value.ToString() ?? string.Empty, true));
            }
        }

        if (disabledKey is not null)
        {
            foreach (var name in disabledKey.GetValueNames())
            {
                var value = disabledKey.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value is not null)
                    items.Add(new StartupItemInfo(name, value.ToString() ?? string.Empty, false));
            }
        }

        return items
            .OrderBy(item => item.IsEnabled ? 0 : 1)
            .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public void SetEnabled(string name, bool enabled)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (enabled)
            Enable(name);
        else
            Disable(name);
    }

    private void Disable(string name)
    {
        using var runKey = Registry.CurrentUser.OpenSubKey(_runKeyPath, writable: true)
            ?? throw new InvalidOperationException("Раздел автозагрузки пользователя не найден.");
        using var disabledKey = Registry.CurrentUser.CreateSubKey(_disabledKeyPath, writable: true)
            ?? throw new InvalidOperationException("Не удалось создать резервный раздел ROK HUD.");

        if (disabledKey.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Эта запись уже отключена.");

        var value = runKey.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is null)
            throw new InvalidOperationException("Запись автозагрузки уже отсутствует.");

        var kind = runKey.GetValueKind(name);
        disabledKey.SetValue(name, value, kind);

        try
        {
            runKey.DeleteValue(name, throwOnMissingValue: true);
        }
        catch
        {
            disabledKey.DeleteValue(name, throwOnMissingValue: false);
            throw;
        }
    }

    private void Enable(string name)
    {
        using var disabledKey = Registry.CurrentUser.OpenSubKey(_disabledKeyPath, writable: true)
            ?? throw new InvalidOperationException("Отключённая запись не найдена.");
        using var runKey = Registry.CurrentUser.CreateSubKey(_runKeyPath, writable: true)
            ?? throw new InvalidOperationException("Не удалось открыть автозагрузку пользователя.");

        var value = disabledKey.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is null)
            throw new InvalidOperationException("Отключённая запись не найдена.");

        if (runKey.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("В автозагрузке уже есть запись с таким именем.");

        var kind = disabledKey.GetValueKind(name);
        runKey.SetValue(name, value, kind);

        try
        {
            disabledKey.DeleteValue(name, throwOnMissingValue: true);
        }
        catch
        {
            runKey.DeleteValue(name, throwOnMissingValue: false);
            throw;
        }
    }
}