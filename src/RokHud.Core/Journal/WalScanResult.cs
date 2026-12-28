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

/// <summary>A single validated record. Payload is transient unless the caller retains it.</summary>
public sealed record WalRecord(ulong Sequence, byte[] Payload, long Offset, long EndOffset);

/// <summary>
/// Summary of a scan. Records are delivered one at a time to the optional visitor so scanning
/// a long-running journal does not retain every payload in memory.
/// </summary>
public sealed record WalScanResult(
    WalScanStatus Status,
    long RecordCount,
    ulong LastSequence,
    long LastValidOffset,
    string? Error = null)
{
    public bool IsClean => Status == WalScanStatus.EndOfFile;
}
