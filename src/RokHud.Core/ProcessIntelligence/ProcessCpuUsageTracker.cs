namespace RokHud.Core.ProcessIntelligence;

public sealed class ProcessCpuUsageTracker
{
    private readonly Dictionary<int, Sample> _samples = [];

    public double? Update(
        int processId,
        long processStartTimeTicks,
        long totalProcessorTimeTicks,
        long timestamp,
        long timestampFrequency,
        int logicalProcessorCount)
    {
        if (processId <= 0)
            throw new ArgumentOutOfRangeException(nameof(processId));

        if (processStartTimeTicks < 0)
            throw new ArgumentOutOfRangeException(nameof(processStartTimeTicks));

        if (totalProcessorTimeTicks < 0)
            throw new ArgumentOutOfRangeException(nameof(totalProcessorTimeTicks));

        if (timestampFrequency <= 0)
            throw new ArgumentOutOfRangeException(nameof(timestampFrequency));

        if (logicalProcessorCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(logicalProcessorCount));

        double? result = null;

        if (_samples.TryGetValue(processId, out var previous)
            && previous.StartTimeTicks == processStartTimeTicks)
        {
            var elapsedTimestampTicks = timestamp - previous.Timestamp;
            var elapsedCpuTicks = totalProcessorTimeTicks - previous.TotalProcessorTimeTicks;

            if (elapsedTimestampTicks > 0 && elapsedCpuTicks >= 0)
            {
                var elapsedWallSeconds = elapsedTimestampTicks / (double)timestampFrequency;
                var elapsedCpuSeconds = elapsedCpuTicks / (double)TimeSpan.TicksPerSecond;
                var percentage = elapsedCpuSeconds
                    / (elapsedWallSeconds * logicalProcessorCount)
                    * 100d;

                if (double.IsFinite(percentage))
                    result = Math.Clamp(percentage, 0d, 100d);
            }
        }

        _samples[processId] = new Sample(
            processStartTimeTicks,
            totalProcessorTimeTicks,
            timestamp);

        return result;
    }

    public void RemoveExitedProcesses(IReadOnlySet<int> activeProcessIds)
    {
        ArgumentNullException.ThrowIfNull(activeProcessIds);

        foreach (var processId in _samples.Keys.ToArray())
        {
            if (!activeProcessIds.Contains(processId))
                _samples.Remove(processId);
        }
    }

    private sealed record Sample(
        long StartTimeTicks,
        long TotalProcessorTimeTicks,
        long Timestamp);
}
