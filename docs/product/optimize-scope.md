# Optimize — product scope and implementation order

## Product structure

The first user-facing application section is **Optimize**. The second major section is **Visualize** (the existing internal architecture domain name remains `Upgrade` for compatibility with the v7.1 baseline).

Visualize is deliberately out of the first implementation phase. Wallpapers, themes, icons, cursors, fonts, accent colors, taskbar/Start/Explorer appearance, sounds, and decorative animations belong there. They must not be mixed into Optimize.

The Optimize section combines two things that Windows currently scatters across Settings, Task Manager, Control Panel, and administrative tools:

1. RokHud's own optimization and diagnostic workspace.
2. A curated Settings Hub that opens the relevant native Windows settings pages directly.

## Read-only startup inventory

`WindowsStartupInventory` reads the standard per-user and machine-wide `Run` / `RunOnce` registry locations in the available registry views, plus the user and common Startup folders.

- Registry commands are preserved as descriptive strings without expanding environment variables.
- Startup-folder items are reported by path; shortcuts are not resolved.
- Shared registrations returned through both registry views are deduplicated.
- Separate completeness flags distinguish a complete empty inventory from registry or folder access failures.
- Discovered commands are never launched, enabled, disabled, deleted, or modified. No elevation is requested.

This is an inventory of standard Windows startup locations, not a claim that every possible autostart mechanism is covered.

## Current read-only resource-monitor implementation

The first Core telemetry slice is implemented by `WindowsResourceMonitor`:

- CPU usage is a system-wide percentage calculated from successive `GetSystemTimes` samples, not this application's process CPU usage. The first sample, counter resets, and invalid deltas produce an unavailable value rather than a guessed percentage.
- On systems with more than 64 logical processors, Windows documents that `GetSystemTimes` reports the primary processor group only.
- The processor count reports logical processors available to the current process, which can be lower than the machine-wide count under affinity or CPU limits. .NET fixes this value at process startup; it does not track affinity/CPU-limit changes made later.
- Physical memory totals and available memory come from `GlobalMemoryStatusEx`.
- Drive capacity is collected only for ready, accessible volumes. `DriveInventoryAvailable` distinguishes volume-enumeration failure from an empty result.
- Network byte counters are cumulative per-adapter OS counters, not transfer rates. Unavailable counters are marked unavailable; loopback is excluded.
- The monitor is read-only, requires no elevation, and does not enumerate process contents or change Windows settings.

API references:
- [GetSystemTimes](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemtimes)
- [MEMORYSTATUSEX](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/ns-sysinfoapi-memorystatusex) and [GlobalMemoryStatusEx](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex)
- [.NET Environment.ProcessorCount](https://learn.microsoft.com/en-us/dotnet/api/system.environment.processorcount)
- [.NET NetworkInterface.GetIPStatistics](https://learn.microsoft.com/en-us/dotnet/api/system.net.networkinformation.networkinterface.getipstatistics)

## Optimize workspace

### 1. Overview

- Windows edition/family, exact build, architecture, uptime, and reboot-pending status when reliably available.
- CPU, memory, disk, and network activity with clear sampling timestamps.
- Storage free-space overview and top-level capacity breakdown.
- Warnings distinguish measured facts from recommendations; no fabricated "health score".

### 2. Startup and background activity

- List startup entries with source, publisher, executable path, and available signature information.
- Explain likely impact using measured startup data where available; never claim an app is slowing boot without evidence.
- Allow users to open the native Startup settings / Task Manager.
- Later: reversible enable/disable operations through a dedicated typed provider and journal.

### 3. Resource and process analysis

- Read-only process list with CPU, memory, disk and network activity where accessible.
- Sort, filter, group by publisher, and identify unusually resource-heavy processes.
- Explain what a process is only when its executable/publisher evidence supports the explanation.
- No automatic process termination and no blanket "debloat" actions.

### 4. Storage maintenance

- Show drive capacity and free space.
- Identify temporary-file categories and estimate reclaimable size before any deletion.
- Preview cleanup targets and exclusions; never delete user documents/downloads or unknown paths.
- Cleanup must be explicit, scoped, logged, and reversible where technically possible.

### 5. Performance controls

- Power mode / power plan status with clear explanation of trade-offs.
- Windows Game Mode status and a shortcut to its native settings.
- Display configuration, visual effects, animation, transparency, wallpapers, themes, icons, cursors, fonts, and shell appearance are reserved for Visualize.
- Startup impact review and background-app permissions.
- Network diagnostics and adapter status; no opaque "internet booster" claims.

### 6. Safe optimization profiles

Profiles are presets of individually visible, typed settings—not scripts:
- **Balanced** — conservative defaults.
- **Performance** — only supported settings with explained power/heat trade-offs.
- **Quiet / Efficiency** — supported power-saving settings.

Every profile must show a before/after preview, supported-build check, required privilege, restart requirement, and rollback availability. No profile may silently disable Windows Update, Defender, firewall, security services, drivers, or arbitrary services.

## Curated Windows Settings Hub

The Optimize section should contain searchable categories with direct links to native `ms-settings:` pages. These are navigation shortcuts, not duplicated settings and not a promise that every URI exists on every Windows build or device SKU. The catalog is based on [Microsoft's documented Settings URI reference](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings); conditional and deprecated entries must be labelled rather than presented as universally available.

Initial groups:
- **System:** Sound, Notifications, Focus, Power, Storage, Shared experiences, Multitasking, Activation, About.
- **Apps:** Installed apps, Default apps, Startup, Optional features.
- **Accounts and sign-in:** Sign-in options, Other users, Access work or school.
- **Network:** Status, Advanced settings, Wi-Fi, Ethernet, VPN, Proxy.
- **Gaming:** Game Mode, Game DVR, Game Bar.
- **Privacy and permissions:** Location, Camera, Microphone, Diagnostics. For Windows 11 per-app background permissions, open Installed apps and then the app's Advanced options.
- **Windows maintenance:** Windows Update, Delivery Optimization, Recovery, Troubleshooting.

Each entry needs a stable ID, category, display name, URI, minimum supported Windows build (only when verified), and a tested/fallback status. An unknown minimum build must remain unspecified rather than implying universal availability. Opening a URI must use the OS shell API with a fixed catalog value; never accept arbitrary command text from a manifest or UI input.

## Safety and implementation gates

- First deliver read-only inventory, measurements, explanations, and Settings Hub navigation.
- Then implement one reversible operation at a time through typed contracts, provider allowlists, WAL journaling, verification, and compensation.
- Do not ship bulk registry tweaks, service-disabling packs, undocumented "debloat" scripts, or fake one-click optimizers.
- Do not request elevation for read-only monitoring or opening Settings.
- Unsupported or unverified Windows builds remain read-only.
- Every displayed measurement includes its source and sampling time; unavailable values are shown as unavailable, not guessed.

## Implementation sequence

1. Reliable OS identity and build detection.
2. Settings Hub catalog and URI compatibility tests.
3. Read-only system inventory and resource telemetry.
4. Startup inventory and impact evidence.
5. Storage analysis with preview-only cleanup.
6. Typed, reversible performance controls, one operation per PR.
7. Optimization profiles built only from already-tested operations.

Visualize begins only after the Optimize section has a useful, tested first release.
