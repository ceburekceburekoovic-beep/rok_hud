namespace RokHud.Core.Journal;

/// <summary>
/// Minimal random-read/append storage boundary used by the WAL and deterministic fault-injection tests.
/// Implementations must not silently truncate existing data.
/// </summary>
public interface IWalStorage : IDisposable
{
    object SyncRoot { get; }
    long Length { get; }
    int Read(long offset, Span<byte> destination);
    void Append(ReadOnlySpan<byte> data);
    void FlushToDisk();
}

/// <summary>File-backed WAL storage. The file is created if absent and never truncated.</summary>
public sealed class FileWalStorage : IWalStorage
{
    private readonly FileStream _stream;
    private readonly object _gate = new();

    public FileWalStorage(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        _stream = new FileStream(
            fullPath,
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.SequentialScan);
    }

    public object SyncRoot => _gate;

    public long Length
    {
        get { lock (_gate) return _stream.Length; }
    }

    public int Read(long offset, Span<byte> destination)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        lock (_gate)
        {
            _stream.Position = offset;
            return _stream.Read(destination);
        }
    }

    public void Append(ReadOnlySpan<byte> data)
    {
        lock (_gate)
        {
            _stream.Position = _stream.Length;
            _stream.Write(data);
        }
    }

    public void FlushToDisk()
    {
        lock (_gate) _stream.Flush(flushToDisk: true);
    }

    public void Dispose()
    {
        lock (_gate) _stream.Dispose();
    }
}
