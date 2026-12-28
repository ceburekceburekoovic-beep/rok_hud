using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace RokHud.Core.Journal;

/// <summary>
/// Append-only framed JSON journal. Existing torn or corrupt tails block further appends;
/// this type deliberately provides no repair or truncation operation.
/// </summary>
public sealed class AppendOnlyWal
{
    private readonly IWalStorage _storage;
    private readonly int _maxRecordSize;
    private readonly object _gate = new();

    public AppendOnlyWal(IWalStorage storage, int maxRecordSize = WalScanner.DefaultMaxRecordSize)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        if (maxRecordSize <= 0) throw new ArgumentOutOfRangeException(nameof(maxRecordSize));
        _maxRecordSize = maxRecordSize;
    }

    public WalScanResult Scan()
    {
        lock (_gate) return WalScanner.Scan(_storage, _maxRecordSize);
    }

    public ulong Append<T>(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var payload = JsonSerializer.SerializeToUtf8Bytes(value);
        return AppendJson(payload);
    }

    public ulong AppendJson(ReadOnlySpan<byte> utf8Json)
    {
        if (utf8Json.IsEmpty || utf8Json.Length > _maxRecordSize)
            throw new ArgumentOutOfRangeException(nameof(utf8Json), "Payload must be within the configured record-size limit.");

        // Validate before touching storage. Require strict UTF-8 and a JSON object/array.
        try
        {
            _ = new UTF8Encoding(false, true).GetString(utf8Json);
            using var document = JsonDocument.Parse(utf8Json.ToArray());
            if (document.RootElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                throw new JsonException("WAL payload root must be an object or array.");
        }
        catch (DecoderFallbackException ex)
        {
            throw new JsonException("WAL payload is not valid UTF-8.", ex);
        }

        lock (_gate)
        {
            var scan = WalScanner.Scan(_storage, _maxRecordSize);
            if (!scan.IsClean)
                throw new InvalidDataException(
                    $"Cannot append to WAL with status {scan.Status}; explicit repair is required. {scan.Error}");

            var sequence = checked((ulong)scan.Records.Count + 1);
            var header = new byte[WalScanner.HeaderSize];
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0, 4), WalScanner.Magic);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4, 2), WalScanner.CurrentVersion);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6, 2), 0);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8, 8), sequence);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16, 4), checked((uint)utf8Json.Length));
            var checksum = Crc32C.Compute(header.AsSpan(0, 20), utf8Json);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20, 4), checksum);

            var frame = new byte[header.Length + utf8Json.Length];
            header.CopyTo(frame, 0);
            utf8Json.CopyTo(frame.AsSpan(header.Length));

            _storage.Append(frame);
            _storage.FlushToDisk();
            return sequence;
        }
    }
}
