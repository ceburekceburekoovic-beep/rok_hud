using System.ComponentModel;
using System.Runtime.CompilerServices;
using RokHud.Core.ProcessIntelligence;

namespace RokHud.UI;

public sealed class ProcessRow : INotifyPropertyChanged
{
    private string _name;
    private double _memoryMb;

    public ProcessRow(ProcessSnapshotEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Id = entry.Id;
        _name = entry.Name;
        _memoryMb = entry.MemoryMb;
    }

    public int Id { get; }

    public string Name
    {
        get => _name;
        private set
        {
            if (_name == value)
            {
                return;
            }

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
            {
                return;
            }

            _memoryMb = value;
            OnPropertyChanged();
        }
    }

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
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
