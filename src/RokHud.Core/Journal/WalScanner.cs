using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace RokHud.Core.Journal;

/// <summary>
/// Sequential, non-mutating WAL scanner. It never truncates, skips, or repairs bytes.
/// All integer fields are little-endian. CRC32C covers header bytes 0..19 and the payload.
/// </summary>
public static class WalScanner
{
    public const uint Magic = 0x314C4157; // "WAL1" on disk in little-endian order
    public const ushort CurrentVersion = 1;
    public const int HeaderSize = 24;
    public const int DefaultMaxRecordSize = 1024 * 1024;

    private const ushort SupportedFlags = 0;

    public static WalScanResult Scan(
        IWalStorage storage,
        int maxRecordSize = DefaultMaxRecordSize,
        Action<WalRecord>? onRecord = null)
    {
        ArgumentNullException.ThrowIfNull(storage);
        if (maxRecordSize <= 0) throw new ArgumentOutOfRangeException(nameof(maxRecordSize));

        long offset = 0;
        long recordCount = 0;
        ulong expectedSequence = 1;
        var fileLength = storage.Length;
        Span<byte> header = stackalloc byte[HeaderSize];

        while (offset < fileLength)
        {
            var remaining = fileLength - offset;
            if (remaining < HeaderSize)
                return Result(WalScanStatus.TornTail, recordCount, expectedSequence - 1, offset, "EOF inside record header.");

            if (!ReadExactly(storage, offset, header))
                return Result(WalScanStatus.TornTail, recordCount, expectedSequence - 1, offset, "EOF while reading record header.");

            var magic = BinaryPrimitives.ReadUInt32LittleEndian(header[..4]);
            var version = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(4, 2));
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(6, 2));
            var sequence = BinaryPrimitives.ReadUInt64LittleEndian(header.Slice(8, 8));
            var payloadLength = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(16, 4));
            var expectedChecksum = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(20, 4));

            if (magic != Magic || flags != SupportedFlags || payloadLength == 0 ||
                payloadLength > maxRecordSize)
                return Result(WalScanStatus.InvalidHeader, recordCount, expectedSequence - 1, offset, "Invalid magic, flags, or payload length.");

            if (version != CurrentVersion)
                return Result(WalScanStatus.UnsupportedVersion, recordCount, expectedSequence - 1, offset, $"Unsupported WAL version {version}.");

            if (sequence != expectedSequence)
                return Result(WalScanStatus.SequenceGap, recordCount, expectedSequence - 1, offset,
                    $"Expected sequence {expectedSequence}, found {sequence}.");

            var recordEnd = checked(offset + HeaderSize + payloadLength);
            if (recordEnd > fileLength)
                return Result(WalScanStatus.TornTail, recordCount, expectedSequence - 1, offset, "EOF inside record payload.");

            var payload = new byte[(int)payloadLength];
            if (!ReadExactly(storage, offset + HeaderSize, payload))
                return Result(WalScanStatus.TornTail, recordCount, expectedSequence - 1, offset, "EOF while reading record payload.");

            var actualChecksum = Crc32C.Compute(header[..20], payload);
            if (actualChecksum != expectedChecksum)
                return Result(WalScanStatus.CorruptChecksum, recordCount, expectedSequence - 1, offset, "CRC32C mismatch.");

            try
            {
                _ = new UTF8Encoding(false, true).GetString(payload);
                using var document = JsonDocument.Parse(payload);
                if (document.RootElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                    return Result(WalScanStatus.CorruptPayload, recordCount, expectedSequence - 1, offset, "WAL JSON payload must be an object or array.");
            }
            catch (Exception ex) when (ex is DecoderFallbackException or JsonException)
            {
                return Result(WalScanStatus.CorruptPayload, recordCount, expectedSequence - 1, offset, "Payload is not valid UTF-8 JSON.");
            }

            onRecord?.Invoke(new WalRecord(sequence, payload, offset, recordEnd));
            recordCount++;
            offset = recordEnd;
            expectedSequence++;
            if (expectedSequence == 0)
                return Result(WalScanStatus.InvalidHeader, recordCount, expectedSequence - 1, offset, "Sequence number exhausted.");
        }

        return Result(WalScanStatus.EndOfFile, recordCount, expectedSequence - 1, offset, null);
    }

    private static WalScanResult Result(
        WalScanStatus status, long recordCount, ulong lastSequence, long validOffset, string? error) =>
        new(status, recordCount, lastSequence, validOffset, error);

    private static bool ReadExactly(IWalStorage storage, long offset, Span<byte> destination)
    {
        var total = 0;
        while (total < destination.Length)
        {
            var read = storage.Read(offset + total, destination[total..]);
            if (read == 0) return false;
            total += read;
        }
        return true;
    }
}

internal static class Crc32C
{
    private const uint Polynomial = 0x82F63B78;
    private static readonly uint[] Table = CreateTable();

    public static uint Compute(ReadOnlySpan<byte> header, ReadOnlySpan<byte> payload)
    {
        var crc = uint.MaxValue;
        foreach (var value in header) crc = Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        foreach (var value in payload) crc = Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        return ~crc;
    }

    private static uint[] CreateTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            var value = i;
            for (var bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? (value >> 1) ^ Polynomial : value >> 1;
            table[i] = value;
        }
        return table;
    }
}
