using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;

namespace RokHud.Core.Journal;

public sealed record JournalReplayResult(
    WalScanResult ScanResult,
    long ReplayedRecords,
    long DuplicateRecords,
    IReadOnlyDictionary<string, TransactionState> FinalStates);

/// <summary>
/// Reconstructs transaction state from a clean WAL. No state is returned for a torn
/// or corrupt journal; repair must be an explicit, separate operation.
/// </summary>
public static class JournalReplay
{
    public static JournalReplayResult Replay(
        IWalStorage storage,
        int maxRecordSize = WalScanner.DefaultMaxRecordSize)
    {
        ArgumentNullException.ThrowIfNull(storage);

        var machine = new TransactionStateMachine();
        long replayedRecords = 0;
        long duplicateRecords = 0;
        ExceptionDispatchInfo? eventError = null;
        WalScanResult scan;

        // Keep the storage stable across the scan and domain replay. FileWalStorage uses
        // the same re-entrant monitor for its own operations.
        lock (storage.SyncRoot)
        {
            scan = WalScanner.Scan(storage, maxRecordSize, record =>
            {
                if (eventError is not null)
                    return;

                try
                {
                    var transactionEvent = JournalEventCodec.DecodeAndValidate(
                        record.Payload,
                        record.Sequence);
                    var outcome = machine.Apply(transactionEvent);

                    replayedRecords++;
                    if (outcome.IsDuplicate)
                        duplicateRecords++;
                }
                catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ArgumentException)
                {
                    // Preserve the original exception type and stack while attaching the
                    // physical WAL record that triggered the domain/codec failure.
                    ex.Data["WalSequence"] = record.Sequence;
                    eventError = ExceptionDispatchInfo.Capture(ex);
                }
            });
        }

        if (!scan.IsClean)
            throw new InvalidDataException(
                $"Cannot replay WAL with status {scan.Status}; explicit repair is required. {scan.Error}");

        eventError?.Throw();

        var snapshot = new ReadOnlyDictionary<string, TransactionState>(
            machine.States.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));

        return new JournalReplayResult(
            scan,
            replayedRecords,
            duplicateRecords,
            snapshot);
    }
}
