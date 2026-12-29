using System.ComponentModel;
using System.Diagnostics;

namespace RokHud.Core.ProcessIntelligence;

public sealed class ProcessSnapshotProvider : IProcessSnapshotProvider
{
    private readonly ProcessCpuUsageTracker _cpuTracker = new();
    private readonly object _cpuSync = new();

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
            var activeProcessIds = new HashSet<int>();
            var timestamp = Stopwatch.GetTimestamp();

            foreach (var process in processes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var processId = process.Id;
                    activeProcessIds.Add(processId);
                    var name = process.ProcessName;
                    var workingSetBytes = process.WorkingSet64;
                    double? cpuPercent = null;

                    try
                    {
                        var startTimeTicks = process.StartTime.ToUniversalTime().Ticks;
                        var processorTimeTicks = process.TotalProcessorTime.Ticks;

                        lock (_cpuSync)
                        {
                            cpuPercent = _cpuTracker.Update(
                                processId,
                                startTimeTicks,
                                processorTimeTicks,
                                timestamp,
                                Stopwatch.Frequency,
                                Environment.ProcessorCount);
                        }
                    }
                    catch (Exception ex) when (
                        ex is InvalidOperationException or
                        Win32Exception or
                        NotSupportedException or
                        System.Security.SecurityException)
                    {
                        // Some protected processes do not expose CPU timing data.
                    }

                    entries.Add(new ProcessSnapshotEntry(
                        processId,
                        name,
                        workingSetBytes,
                        cpuPercent));
                }
                catch (Exception ex) when (
                    ex is InvalidOperationException or
                    Win32Exception or
                    NotSupportedException)
                {
                    // A process may exit or become inaccessible mid-snapshot.
                }
            }

            lock (_cpuSync)
            {
                _cpuTracker.RemoveExitedProcesses(activeProcessIds);
            }

            return Array.AsReadOnly(
                entries
                    .OrderByDescending(entry => entry.WorkingSetBytes)
                    .ToArray());
        }
        finally
        {
            foreach (var process in processes)
            {
                try
                {
                    process.Dispose();
                }
                catch
                {
                    // Continue disposing the remaining process handles.
                }
            }
        }
    }
}
