using System.ComponentModel;
using System.Diagnostics;

namespace RokHud.Core.ProcessIntelligence;

public sealed class ProcessSnapshotProvider : IProcessSnapshotProvider
{
    public IReadOnlyList<ProcessSnapshotEntry> GetSnapshot(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex) when (
            ex is Win32Exception or
            InvalidOperationException or
            NotSupportedException)
        {
            throw new InvalidOperationException(
                "Unable to enumerate system processes.", ex);
        }

        try
        {
            var entries = new List<ProcessSnapshotEntry>(processes.Length);

            foreach (var process in processes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    entries.Add(new ProcessSnapshotEntry(
                        process.Id,
                        process.ProcessName,
                        process.WorkingSet64));
                }
                catch (Exception ex) when (
                    ex is InvalidOperationException or
                    Win32Exception or
                    NotSupportedException)
                {
                    // A process may exit or become inaccessible mid-snapshot.
                }
            }

            return Array.AsReadOnly(
                entries
                    .OrderByDescending(entry => entry.WorkingSetBytes)
                    .ToArray());
        }
        finally
        {
            // Dispose the entire array, including entries not yet visited if
            // cancellation or an unexpected exception interrupts enumeration.
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }
}

