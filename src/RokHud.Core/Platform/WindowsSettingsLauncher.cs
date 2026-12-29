using System.Diagnostics;

namespace RokHud.Core.Platform;

/// <summary>
/// Opens a native Windows Settings page by a stable ID from the application-owned catalog.
/// The caller cannot supply an arbitrary URI or command line.
/// </summary>
public sealed class WindowsSettingsLauncher
{
    /// <summary>
    /// Launches the Settings page associated with a catalog ID.
    /// This operation opens a user-interface page and does not change its settings.
    /// </summary>
    public Process? LaunchById(string settingsId)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows Settings can only be opened on Windows.");

        return Process.Start(CreateStartInfo(settingsId));
    }

    /// <summary>
    /// Creates the fixed shell activation request for a catalog ID.
    /// This method is separated from process launch so the request can be validated without
    /// opening an interactive Settings window in automated tests.
    /// </summary>
    public static ProcessStartInfo CreateStartInfo(string settingsId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsId);

        var link = WindowsSettingsCatalog.FindById(settingsId)
            ?? throw new KeyNotFoundException($"Unknown Windows Settings ID '{settingsId}'.");

        return new ProcessStartInfo
        {
            FileName = link.Uri,
            UseShellExecute = true
        };
    }
}
