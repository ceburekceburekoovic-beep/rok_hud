using System.Text;
using Xunit;
using RokHud.Core.Journal;

namespace RokHud.Core.Tests;

public sealed class AppendOnlyWalTests
{
    [Fact]
    public void Append_ReopenAndScan_ReturnsOrderedRecords()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage);
        Assert.Equal(1UL, wal.Append(new { action = "one" }));
        Assert.Equal(2UL, wal.Append(new { action = "two" }));

        var seen = new List<WalRecord>();
        var scan = WalScanner.Scan(storage, onRecord: seen.Add);
        Assert.Equal(WalScanStatus.EndOfFile, scan.Status);
        Assert.Equal(2L, scan.RecordCount);
        Assert.Equal(new ulong[] { 1, 2 }, seen.Select(record => record.Sequence));
        Assert.Equal(2, storage.FlushCount);
        Assert.Equal(scan.LastValidOffset, storage.Length);
    }

    [Fact]
    public void FileStorage_ReopenAndAppend_PreservesValidatedJournal()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.wal");
        try
        {
            using (var firstStorage = new FileWalStorage(path))
            {
                var firstWal = new AppendOnlyWal(firstStorage);
                Assert.Equal(1UL, firstWal.Append(new { action = "before-reopen" }));
            }

            using (var secondStorage = new FileWalStorage(path))
            {
                var secondWal = new AppendOnlyWal(secondStorage);
                var scan = secondWal.Scan();
                Assert.Equal(WalScanStatus.EndOfFile, scan.Status);
                Assert.Equal(1L, scan.RecordCount);
                Assert.Equal(1UL, scan.LastSequence);
                Assert.Equal(2UL, secondWal.Append(new { action = "after-reopen" }));
            }
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void MultipleWalInstances_SharedStorage_AllocateUniqueSequences()
    {
        using var storage = new MemoryWalStorage();
        var first = new AppendOnlyWal(storage);
        var second = new AppendOnlyWal(storage);

        Parallel.For(0, 40, index =>
        {
            var wal = index % 2 == 0 ? first : second;
            wal.Append(new { index });
        });

        var result = WalScanner.Scan(storage);
        Assert.Equal(WalScanStatus.EndOfFile, result.Status);
        Assert.Equal(40L, result.RecordCount);
        Assert.Equal(40UL, result.LastSequence);
    }

    [Fact]
    public void Scanner_ReportsIncompleteHeaderAsTornTail()
    {
        using var storage = new MemoryWalStorage();
        storage.Append(new byte[] { 1, 2, 3 });
        var result = WalScanner.Scan(storage);
        Assert.Equal(WalScanStatus.TornTail, result.Status);
        Assert.Equal(0, result.LastValidOffset);
    }

    [Fact]
    public void Scanner_ReportsPartialNextHeaderAsTornTail()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Encoding.UTF8.GetBytes("{\"a\":1}"));
        var validLength = storage.Length;
        storage.Append(new byte[] { 0x57, 0x41, 0x4C, 0x31 }); // partial next header
        var result = WalScanner.Scan(storage);
        Assert.Equal(WalScanStatus.TornTail, result.Status);
        Assert.Equal(1L, result.RecordCount);
        Assert.Equal(validLength, result.LastValidOffset);
    }

    [Fact]
    public void Scanner_ReportsIncompletePayloadAsTornTail()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Encoding.UTF8.GetBytes("{\"a\":1}"));
        storage.Truncate(storage.Length - 2);

        var result = WalScanner.Scan(storage);
        Assert.Equal(WalScanStatus.TornTail, result.Status);
        Assert.Equal(0L, result.RecordCount);
        Assert.Equal(0, result.LastValidOffset);
    }

    [Fact]
    public void Append_RefusesToContinueAfterTornTail()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Encoding.UTF8.GetBytes("{\"a\":1}"));
        storage.Append(new byte[] { 1, 2 });
        Assert.Throws<InvalidDataException>(() => wal.AppendJson(Encoding.UTF8.GetBytes("{\"b\":2}")));
    }

    [Fact]
    public void Scanner_DetectsPayloadChecksumCorruption()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Encoding.UTF8.GetBytes("{\"a\":1}"));
        storage.CorruptByte(WalScanner.HeaderSize + 2);
        Assert.Equal(WalScanStatus.CorruptChecksum, WalScanner.Scan(storage).Status);
    }

    [Fact]
    public void Scanner_DetectsHeaderMutation()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Encoding.UTF8.GetBytes("{\"a\":1}"));
        storage.CorruptByte(8);
        Assert.Equal(WalScanStatus.SequenceGap, WalScanner.Scan(storage).Status);
    }

    [Fact]
    public void Scanner_RejectsZeroAndOversizedLengthsBeforePayloadRead()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage, maxRecordSize: 16);
        wal.AppendJson(Encoding.UTF8.GetBytes("{\"a\":1}"));
        storage.CorruptUInt32(16, 0);
        Assert.Equal(WalScanStatus.InvalidHeader, WalScanner.Scan(storage, 16).Status);

        storage.Clear();
        storage.Append(new byte[WalScanner.HeaderSize]);
        storage.CorruptUInt32(16, 17);
        Assert.Equal(WalScanStatus.InvalidHeader, WalScanner.Scan(storage, 16).Status);
    }

    [Fact]
    public void Scanner_ReportsUnsupportedVersionAndSequenceGap()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Encoding.UTF8.GetBytes("{\"a\":1}"));
        storage.CorruptUInt16(4, 99);
        Assert.Equal(WalScanStatus.UnsupportedVersion, WalScanner.Scan(storage).Status);

        storage.Clear();
        wal.AppendJson(Encoding.UTF8.GetBytes("{\"a\":1}"));
        storage.CorruptUInt64(8, 3);
        Assert.Equal(WalScanStatus.SequenceGap, WalScanner.Scan(storage).Status);
    }

    [Fact]
    public void Append_RejectsInvalidJsonBeforeWriting()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage);
        Assert.ThrowsAny<System.Text.Json.JsonException>(() =>
            wal.AppendJson(Encoding.UTF8.GetBytes("not-json")));
        Assert.Equal(0, storage.Length);
    }

    [Fact]
    public void Append_AfterPartialWriteFailure_IsBlockedUntilExplicitRepair()
    {
        using var storage = new MemoryWalStorage { FailNextAppendAfterBytes = 7 };
        var wal = new AppendOnlyWal(storage);
        Assert.Throws<IOException>(() => wal.AppendJson(Encoding.UTF8.GetBytes("{\"first\":true}")));
        Assert.Equal(WalScanStatus.TornTail, WalScanner.Scan(storage).Status);
        Assert.Throws<InvalidDataException>(() =>
            wal.AppendJson(Encoding.UTF8.GetBytes("{\"second\":true}")));
    }

    [Fact]
    public void Append_RejectsPayloadOverLimitWithoutWriting()
    {
        using var storage = new MemoryWalStorage();
        var wal = new AppendOnlyWal(storage, maxRecordSize: 4);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            wal.AppendJson(Encoding.UTF8.GetBytes("{\"x\":1}")));
        Assert.Equal(0, storage.Length);
    }

    private sealed class MemoryWalStorage : IWalStorage
    {
        private readonly List<byte> _bytes = [];
        public object SyncRoot { get; } = new();
        public int FlushCount { get; private set; }
        public int FailNextAppendAfterBytes { get; set; }
        public long Length => _bytes.Count;

        public int Read(long offset, Span<byte> destination)
        {
            if (offset >= _bytes.Count) return 0;
            var count = Math.Min(destination.Length, _bytes.Count - (int)offset);
            for (var i = 0; i < count; i++) destination[i] = _bytes[(int)offset + i];
            return count;
        }

        public void Append(ReadOnlySpan<byte> data)
        {
            if (FailNextAppendAfterBytes > 0)
            {
                var count = Math.Min(FailNextAppendAfterBytes, data.Length);
                for (var i = 0; i < count; i++) _bytes.Add(data[i]);
                FailNextAppendAfterBytes = 0;
                throw new IOException("Injected partial append failure.");
            }

            foreach (var value in data) _bytes.Add(value);
        }

        public void FlushToDisk() => FlushCount++;
        public void CorruptByte(int offset) => _bytes[offset] ^= 0x40;
        public void CorruptUInt16(int offset, ushort value)
        {
            var bytes = BitConverter.GetBytes(value);
            for (var i = 0; i < bytes.Length; i++) _bytes[offset + i] = bytes[i];
        }
        public void CorruptUInt32(int offset, uint value)
        {
            var bytes = BitConverter.GetBytes(value);
            for (var i = 0; i < bytes.Length; i++) _bytes[offset + i] = bytes[i];
        }
        public void CorruptUInt64(int offset, ulong value)
        {
            var bytes = BitConverter.GetBytes(value);
            for (var i = 0; i < bytes.Length; i++) _bytes[offset + i] = bytes[i];
        }
        public void Clear() => _bytes.Clear();
        public void Truncate(long length)
        {
            if (length < 0 || length > _bytes.Count) throw new ArgumentOutOfRangeException(nameof(length));
            _bytes.RemoveRange((int)length, _bytes.Count - (int)length);
        }
        public void Dispose() { }
    }
}
