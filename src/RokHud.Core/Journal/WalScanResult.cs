namespace RokHud.Core.Journal;

public enum WalScanStatus
{
    EndOfFile,
    TornTail,
    InvalidHeader,
    UnsupportedVersion,
    SequenceGap,
    CorruptChecksum,
    CorruptPayload
}

public sealed record WalRecord(ulong Sequence, byte[] Payload, long Offset, long EndOffset);

public sealed record WalScanResult(
    WalScanStatus Status,
    IReadOnlyList<WalRecord> Records,
    long LastValidOffset,
    string? Error = null)
{
    public bool IsClean => Status == WalScanStatus.EndOfFile;
}
