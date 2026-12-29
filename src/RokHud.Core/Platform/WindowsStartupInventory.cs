using Microsoft.Win32;
using System.Security;
using System.Runtime.Versioning;

namespace RokHud.Core.Platform;

public enum StartupEntrySource
{
    RegistryRun,
    RegistryRunOnce,
    UserStartupFolder,
    CommonStartupFolder
}

public enum StartupEntryScope
{
    CurrentUser,
    LocalMachine
}

public enum StartupRegistryView
{
    Default,
    Registry32,
    Registry64
}

/// <summary>
/// A discovered startup registration. CommandOrPath is descriptive data only and is never executed.
/// </summary>
public sealed record StartupEntry(
    string Name,
    string CommandOrPath,
    StartupEntrySource Source,
    StartupEntryScope Scope,
    string Location,
    StartupRegistryView? RegistryView);

/// <summary>
/// Read-only startup inventory. Completeness flags distinguish a complete empty result
/// from sources that could not be inspected.
/// </summary>
public sealed record StartupInventorySnapshot(
    DateTimeOffset SampledAtUtc,
    bool RegistryInventoryComplete,
    bool StartupFoldersComplete,
    IReadOnlyList<StartupEntry> Entries);

/// <summary>
/// Reads standard Windows Run/RunOnce registry locations and Startup folders.
/// This class never writes to the registry, changes startup configuration, resolves
/// shortcuts, or launches discovered commands.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsStartupInventory
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";

    public StartupInventorySnapshot Capture()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("WindowsStartupInventory is available only on Windows.");

        var entries = new List<StartupEntry>();
        var registryComplete = true;
        var foldersComplete = true;

        var views = Environment.Is64BitOperatingSystem
            ? new[] { RegistryView.Registry64, RegistryView.Registry32 }
            : new[] { RegistryView.Default };

        foreach (var view in views)
        {
            CaptureRegistryKey(
                RegistryHive.CurrentUser, StartupEntryScope.CurrentUser, RunKey,
                StartupEntrySource.RegistryRun, view, entries, ref registryComplete);
            CaptureRegistryKey(
                RegistryHive.CurrentUser, StartupEntryScope.CurrentUser, RunOnceKey,
                StartupEntrySource.RegistryRunOnce, view, entries, ref registryComplete);
            CaptureRegistryKey(
                RegistryHive.LocalMachine, StartupEntryScope.LocalMachine, RunKey,
                StartupEntrySource.RegistryRun, view, entries, ref registryComplete);
            CaptureRegistryKey(
                RegistryHive.LocalMachine, StartupEntryScope.LocalMachine, RunOnceKey,
                StartupEntrySource.RegistryRunOnce, view, entries, ref registryComplete);
        }

        CaptureStartupFolder(
            Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            StartupEntryScope.CurrentUser,
            StartupEntrySource.UserStartupFolder,
            entries,
            ref foldersComplete);

        CaptureStartupFolder(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
            StartupEntryScope.LocalMachine,
            StartupEntrySource.CommonStartupFolder,
            entries,
            ref foldersComplete);

        return new StartupInventorySnapshot(
            DateTimeOffset.UtcNow,
            registryComplete,
            foldersComplete,
            Array.AsReadOnly(entries.ToArray()));
    }

    private static void CaptureRegistryKey(
        RegistryHive hive,
        StartupEntryScope scope,
        string subKeyPath,
        StartupEntrySource source,
        RegistryView view,
        List<StartupEntry> entries,
        ref bool complete)
    {
        var viewLabel = ToViewLabel(view);
        var hiveLabel = hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM";
        var location = $"{hiveLabel}\\{subKeyPath}";

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKeyPath, writable: false);
            if (key is null)
                return;

            foreach (var valueName in key.GetValueNames())
            {
                try
                {
                    var kind = key.GetValueKind(valueName);
                    if (kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString))
                        continue;

                    var command = key.GetValue(
                        valueName,
                        defaultValue: null,
                        RegistryValueOptions.DoNotExpandEnvironmentNames) as string;

                    if (string.IsNullOrWhiteSpace(command))
                        continue;

                    // Some Windows registry locations are shared across WOW64 views.
                    // Keep identical registrations once while retaining genuinely different
                    // 32-bit and 64-bit command values.
                    if (entries.Any(existing =>
                            existing.Source == source &&
                            existing.Scope == scope &&
                            string.Equals(existing.Name, valueName, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(existing.CommandOrPath, command, StringComparison.Ordinal)))
                        continue;

                    entries.Add(new StartupEntry(
                        valueName,
                        command,
                        source,
                        scope,
                        $"{location}\\{valueName}",
                        viewLabel));
                }
                catch (Exception ex) when (IsReadFailure(ex))
                {
                    complete = false;
                }
            }
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            complete = false;
        }
    }

    private static void CaptureStartupFolder(
        string folderPath,
        StartupEntryScope scope,
        StartupEntrySource source,
        List<StartupEntry> entries,
        ref bool complete)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            // Windows may not expose a common Startup folder for this installation.
            // With no known path there is no folder to enumerate, so this is an empty source.
            return;
        }

        try
        {
            // A missing Startup folder is a valid empty source on some Windows
            // installations. Enumerate directly so access-denied and I/O failures
            // remain distinguishable from a missing directory.
            foreach (var path in Directory.EnumerateFileSystemEntries(folderPath))
            {
                var name = Path.GetFileName(path);
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                entries.Add(new StartupEntry(
                    name,
                    path,
                    source,
                    scope,
                    folderPath,
                    RegistryView: null));
            }
        }
        catch (DirectoryNotFoundException)
        {
            // An absent Startup folder contributes no entries and is a complete result.
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            complete = false;
        }
    }

    private static StartupRegistryView ToViewLabel(RegistryView view) =>
        view switch
        {
            RegistryView.Registry32 => StartupRegistryView.Registry32,
            RegistryView.Registry64 => StartupRegistryView.Registry64,
            _ => StartupRegistryView.Default
        };

    private static bool IsReadFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or SecurityException or
            PlatformNotSupportedException or ObjectDisposedException or ArgumentException;
}
