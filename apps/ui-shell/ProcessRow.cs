using System.ComponentModel;
using System.Runtime.CompilerServices;
using RokHud.Core.ProcessIntelligence;

namespace RokHud.UI;

public sealed class ProcessRow : INotifyPropertyChanged
{
    private string _name;
    private double _memoryMb;
    private double? _cpuPercent;

    public ProcessRow(ProcessSnapshotEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Id = entry.Id;
        _name = entry.Name;
        _memoryMb = entry.MemoryMb;
        _cpuPercent = entry.CpuPercent;
    }

    public int Id { get; }

    public string Name
    {
        get => _name;
        private set
        {
            if (_name == value)
                return;

            _name = value;
            OnPropertyChanged();
        }
    }

    public double MemoryMb
    {
        get => _memoryMb;
        private set
        {
            if (Math.Abs(_memoryMb - value) < 0.05)
                return;

            _memoryMb = value;
            OnPropertyChanged();
        }
    }

    public double? CpuPercent
    {
        get => _cpuPercent;
        private set
        {
            if (_cpuPercent == value)
                return;

            _cpuPercent = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CpuDisplay));
        }
    }

    public string CpuDisplay => CpuPercent is { } value
        ? $"{value:F1}%"
        : "—";

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(ProcessSnapshotEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.Id != Id)
        {
            throw new ArgumentException(
                "A process row can only be updated with the same process ID.",
                nameof(entry));
        }

        Name = entry.Name;
        MemoryMb = entry.MemoryMb;
        CpuPercent = entry.CpuPercent;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
