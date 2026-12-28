# ROK HUD — Preview status

This document describes the first usable Windows UI preview. It is not a claim that the full Optimize/Upgrade product is complete.

## Available now

### Overview
- Machine name and Windows version.
- Logical processor count.
- Available space on the Windows system drive.

### Process Intelligence
- Read-only process enumeration.
- PID, process name, CPU usage, and working-set memory.
- CPU is sampled between snapshots, normalized by logical processor count, and capped at 100%.
- PID reuse resets the CPU baseline.
- Search by process name or PID.
- Memory sorting and filtered-result count.
- Automatic refresh with a guard against overlapping snapshots.

### Optimize
- Enumerate Windows power schemes.
- Select a scheme and explicitly confirm before activation.
- Re-read the active scheme after the change to verify the result.
- Unknown scheme IDs are rejected.

### Upgrade
- Read the current desktop wallpaper.
- Show a thumbnail preview when the current image is accessible.
- Select JPG, JPEG, PNG, BMP, TIF, or TIFF images.
- Validate the selected path and file before calling the Windows API.
- Require explicit confirmation before changing the wallpaper.

## Not implemented yet

- Startup application management.
- Service and scheduled-task optimization.
- Registry optimization.
- Bulk optimization profiles.
- Theme packs beyond wallpaper selection.
- Broker/elevation workflows and privileged providers.
- Snapshot rollback, recovery CLI behavior, and packaging/signing pipeline.

Do not describe these unfinished areas as working features.

## Safety boundaries

- Process Intelligence is read-only.
- Power-plan changes are limited to schemes returned by powercfg /list; no arbitrary command text is accepted.
- Wallpaper changes require a file chosen by the user and a confirmation.
- The preview does not automatically change system settings during startup.
- No active power plan or wallpaper was changed during validation.

## Build and test

From the repository root:

```powershell
dotnet test tests/RokHud.Core.Tests/RokHud.Core.Tests.csproj -c Release
dotnet test tests/RokHud.Windows.Tests/RokHud.Windows.Tests.csproj -c Release
dotnet publish apps/ui-shell/RokHud.UI.csproj -c Release -r win-x64 --self-contained false -o artifacts/publish
```

The published preview is launched with artifacts/publish/RokHud.UI.exe.
