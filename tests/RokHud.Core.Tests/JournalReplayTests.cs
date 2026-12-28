using System.Text;
using RokHud.Core.Journal;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class JournalReplayTests
{
    [Fact]
    public void TransactionStateMachine_AllowsExpectedTransitions()
    {
        var machine = new TransactionStateMachine();

        Assert.True(machine.Apply(Event("tx-a", 1, "a-prepare", TransactionState.Prepared)).Applied);
        Assert.True(machine.Apply(Event("tx-a", 2, "a-commit", TransactionState.Committed)).Applied);
        Assert.True(machine.Apply(Event("tx-a", 3, "a-compensate", TransactionState.Compensated)).Applied);
        Assert.True(machine.Apply(Event("tx-b", 4, "b-prepare", TransactionState.Prepared)).Applied);
        Assert.True(machine.Apply(Event("tx-c", 5, "c-prepare", TransactionState.Prepared)).Applied);
        Assert.True(machine.Apply(Event("tx-c", 6, "c-abort", TransactionState.Aborted)).Applied);

        Assert.Equal(TransactionState.Compensated, machine.States["tx-a"]);
        Assert.Equal(TransactionState.Prepared, machine.States["tx-b"]);
        Assert.Equal(TransactionState.Aborted, machine.States["tx-c"]);
    }

    [Theory]
    [InlineData(TransactionState.Committed)]
    [InlineData(TransactionState.Aborted)]
    [InlineData(TransactionState.Compensated)]
    public void TransactionStateMachine_RequiresPreparedAsInitialState(TransactionState initial)
    {
        var machine = new TransactionStateMachine();
        Assert.Throws<InvalidOperationException>(() =>
            machine.Apply(Event("tx-a", 1, "key", initial)));
        Assert.Empty(machine.States);
        Assert.Equal(1UL, machine.ExpectedSequence);
    }

    [Theory]
    [InlineData(TransactionState.Aborted, TransactionState.Committed)]
    [InlineData(TransactionState.Committed, TransactionState.Aborted)]
    [InlineData(TransactionState.Compensated, TransactionState.Committed)]
    public void TransactionStateMachine_RejectsInvalidTransitions(
        TransactionState current,
        TransactionState next)
    {
        var machine = new TransactionStateMachine();
        machine.Apply(Event("tx-a", 1, "prepare", TransactionState.Prepared));

        ulong nextSequence;
        if (current == TransactionState.Compensated)
        {
            machine.Apply(Event("tx-a", 2, "commit", TransactionState.Committed));
            machine.Apply(Event("tx-a", 3, "compensate", TransactionState.Compensated));
            nextSequence = 4;
        }
        else
        {
            machine.Apply(Event("tx-a", 2, "terminal", current));
            nextSequence = 3;
        }

        var before = machine.States.ToDictionary(pair => pair.Key, pair => pair.Value);
        var expectedSequence = machine.ExpectedSequence;
        Assert.Throws<InvalidOperationException>(() =>
            machine.Apply(Event("tx-a", nextSequence, "invalid", next)));

        Assert.Equal(before, machine.States);
        Assert.Equal(expectedSequence, machine.ExpectedSequence);
    }

    [Fact]
    public void TransactionStateMachine_RepeatedOldEventIsDuplicateWithoutStateRollback()
    {
        var machine = new TransactionStateMachine();
        machine.Apply(Event("tx-a", 1, "same-key", TransactionState.Prepared));
        machine.Apply(Event("tx-a", 2, "commit", TransactionState.Committed));

        var outcome = machine.Apply(Event("tx-a", 3, "same-key", TransactionState.Prepared));

        Assert.False(outcome.Applied);
        Assert.True(outcome.IsDuplicate);
        Assert.Equal(TransactionState.Committed, outcome.CurrentState);
        Assert.Equal(TransactionState.Committed, machine.States["tx-a"]);
        Assert.Equal(4UL, machine.ExpectedSequence);
    }

    [Fact]
    public void TransactionStateMachine_RejectsIdempotencyKeyReuseWithDifferentIdentityAtomically()
    {
        var machine = new TransactionStateMachine();
        machine.Apply(Event("tx-a", 1, "same-key", TransactionState.Prepared));

        Assert.Throws<InvalidOperationException>(() =>
            machine.Apply(Event("tx-a", 2, "same-key", TransactionState.Committed, "DifferentEvent")));

        Assert.Equal(TransactionState.Prepared, machine.States["tx-a"]);
        Assert.Equal(2UL, machine.ExpectedSequence);

        Assert.Throws<InvalidOperationException>(() =>
            machine.Apply(Event("tx-a", 2, "same-key", TransactionState.Committed)));

        Assert.Equal(TransactionState.Prepared, machine.States["tx-a"]);
        Assert.Equal(2UL, machine.ExpectedSequence);
    }

    [Fact]
    public void TransactionStateMachine_RejectsSequenceGapAndRollbackWithoutMutation()
    {
        var machine = new TransactionStateMachine();
        Assert.Throws<InvalidOperationException>(() =>
            machine.Apply(Event("tx-a", 2, "key", TransactionState.Prepared)));
        Assert.Empty(machine.States);
        Assert.Equal(1UL, machine.ExpectedSequence);

        machine.Apply(Event("tx-a", 1, "key", TransactionState.Prepared));
        var before = machine.States.ToDictionary(pair => pair.Key, pair => pair.Value);

        Assert.Throws<InvalidOperationException>(() =>
            machine.Apply(Event("tx-a", 1, "older", TransactionState.Committed)));
        Assert.Equal(before, machine.States);
        Assert.Equal(2UL, machine.ExpectedSequence);
    }

    [Fact]
    public void TransactionStateMachine_RejectsSequenceExhaustionBeforeMutation()
    {
        var machine = new TransactionStateMachine(ulong.MaxValue);

        Assert.Throws<InvalidOperationException>(() =>
            machine.Apply(Event("tx-a", ulong.MaxValue, "key", TransactionState.Prepared)));

        Assert.Empty(machine.States);
        Assert.Equal(0, machine.Count);
        Assert.Equal(ulong.MaxValue, machine.ExpectedSequence);
    }


    [Fact]
    public void TransactionStateMachine_RejectsUndefinedEnumValueAtomically()
    {
        var machine = new TransactionStateMachine();

        Assert.Throws<InvalidOperationException>(() =>
            machine.Apply(Event("tx-a", 1, "key", (TransactionState)999)));

        Assert.Empty(machine.States);
        Assert.Equal(1UL, machine.ExpectedSequence);
    }

    [Fact]
    public void TransactionStateMachine_StatesCannotMutateInternalDictionary()
    {
        var machine = new TransactionStateMachine();
        machine.Apply(Event("tx-a", 1, "key", TransactionState.Prepared));

        var mutableView = Assert.IsAssignableFrom<IDictionary<string, TransactionState>>(machine.States);
        Assert.Throws<NotSupportedException>(() =>
            mutableView.Add("tx-b", TransactionState.Prepared));

        Assert.Single(machine.States);
        Assert.False(machine.States.ContainsKey("tx-b"));
    }

    [Fact]
    public void JournalEventCodec_RejectsNumericStateAndDuplicateProperties()
    {
        var numericState = Encoding.UTF8.GetBytes(
            """{"event_type":"TransactionStateChanged","tx_id":"tx-a","sequence":1,"idempotency_key":"k","target_state":"0"}""");
        Assert.Throws<InvalidDataException>(() => JournalEventCodec.DecodeAndValidate(numericState, 1));

        var duplicateState = Encoding.UTF8.GetBytes(
            """{"event_type":"TransactionStateChanged","tx_id":"tx-a","sequence":1,"idempotency_key":"k","target_state":"Prepared","target_state":"Committed"}""");
        Assert.Throws<InvalidDataException>(() => JournalEventCodec.DecodeAndValidate(duplicateState, 1));
    }

    [Fact]
    public void JournalEventCodec_RejectsUnknownFieldsAndSequenceMismatch()
    {
        var unknownField = Encoding.UTF8.GetBytes(
            """{"event_type":"TransactionStateChanged","tx_id":"tx-a","sequence":1,"idempotency_key":"k","target_state":"Prepared","extra":true}""");
        Assert.Throws<InvalidDataException>(() => JournalEventCodec.DecodeAndValidate(unknownField, 1));

        var wrongSequence = Encoding.UTF8.GetBytes(
            """{"event_type":"TransactionStateChanged","tx_id":"tx-a","sequence":2,"idempotency_key":"k","target_state":"Prepared"}""");
        Assert.Throws<InvalidDataException>(() => JournalEventCodec.DecodeAndValidate(wrongSequence, 1));
    }

    [Fact]
    public void JournalEventCodec_RejectsUnknownEventTypeAndMissingRequiredFields()
    {
        var unknownEventType = Encoding.UTF8.GetBytes(
            """{"event_type":"UnknownEvent","tx_id":"tx-a","sequence":1,"idempotency_key":"k","target_state":"Prepared"}""");
        Assert.Throws<InvalidDataException>(() => JournalEventCodec.DecodeAndValidate(unknownEventType, 1));

        var missingIdempotencyKey = Encoding.UTF8.GetBytes(
            """{"event_type":"TransactionStateChanged","tx_id":"tx-a","sequence":1,"target_state":"Prepared"}""");
        Assert.Throws<InvalidDataException>(() => JournalEventCodec.DecodeAndValidate(missingIdempotencyKey, 1));
    }

    [Fact]
    public void JournalReplay_FinalSnapshotCannotBeMutated()
    {
        using var storage = new TestWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Payload(1, "tx-a", "prepare", "Prepared"));

        var result = JournalReplay.Replay(storage);
        var mutableView = Assert.IsAssignableFrom<IDictionary<string, TransactionState>>(result.FinalStates);

        Assert.Throws<NotSupportedException>(() =>
            mutableView.Add("tx-b", TransactionState.Prepared));
        Assert.Single(result.FinalStates);
    }

    [Fact]
    public void JournalReplay_ReopenAndReplay_RestoresDeterministicSnapshotAndDuplicateCount()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rokhud-replay-{Guid.NewGuid():N}.wal");
        try
        {
            using (var storage = new FileWalStorage(path))
            {
                var wal = new AppendOnlyWal(storage);
                wal.AppendJson(Payload(1, "tx-a", "prepare", "Prepared"));
                wal.AppendJson(Payload(2, "tx-a", "commit", "Committed"));
                wal.AppendJson(Payload(3, "tx-a", "prepare", "Prepared"));
            }

            JournalReplayResult first;
            using (var reopened = new FileWalStorage(path))
                first = JournalReplay.Replay(reopened);

            JournalReplayResult second;
            using (var reopened = new FileWalStorage(path))
                second = JournalReplay.Replay(reopened);

            Assert.Equal(WalScanStatus.EndOfFile, first.ScanResult.Status);
            Assert.Equal(3, first.ReplayedRecords);
            Assert.Equal(1, first.DuplicateRecords);
            Assert.Equal(TransactionState.Committed, first.FinalStates["tx-a"]);
            Assert.Equal(first.FinalStates, second.FinalStates);
            Assert.Equal(first.ReplayedRecords, second.ReplayedRecords);
            Assert.Equal(first.DuplicateRecords, second.DuplicateRecords);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void JournalReplay_RejectsTornTailAndDoesNotReturnPartialSnapshot()
    {
        using var storage = new TestWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Payload(1, "tx-a", "prepare", "Prepared"));
        storage.Append(new byte[] { 0x57, 0x41 });

        Assert.Throws<InvalidDataException>(() => JournalReplay.Replay(storage));
    }

    [Fact]
    public void JournalReplay_RejectsConflictingDuplicateWithoutReturningSnapshot()
    {
        using var storage = new TestWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Payload(1, "tx-a", "same", "Prepared"));
        wal.AppendJson(Payload(2, "tx-a", "same", "Committed"));

        Assert.Throws<InvalidOperationException>(() => JournalReplay.Replay(storage));
    }


    [Fact]
    public void JournalEventCodec_RejectsNestedDuplicatePropertiesInsideArray()
    {
        var nestedDuplicate = Encoding.UTF8.GetBytes(
            """{"event_type":"TransactionStateChanged","tx_id":"tx-a","sequence":1,"idempotency_key":"k","target_state":"Prepared","ignored":[{"value":1,"value":2}]}""");

        Assert.Throws<InvalidDataException>(() =>
            JournalEventCodec.DecodeAndValidate(nestedDuplicate, 1));
    }

    [Theory]
    [InlineData("tx_id", "")]
    [InlineData("tx_id", "   ")]
    [InlineData("idempotency_key", "")]
    [InlineData("idempotency_key", "  ")]
    public void JournalEventCodec_RejectsEmptyOrWhitespaceRequiredIdentifiers(
        string field,
        string invalidValue)
    {
        var txId = field == "tx_id" ? invalidValue : "tx-a";
        var idempotencyKey = field == "idempotency_key" ? invalidValue : "k";
        var payload = Encoding.UTF8.GetBytes(
            $$"""{"event_type":"TransactionStateChanged","tx_id":"{{txId}}","sequence":1,"idempotency_key":"{{idempotencyKey}}","target_state":"Prepared"}""");

        Assert.Throws<InvalidDataException>(() =>
            JournalEventCodec.DecodeAndValidate(payload, 1));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("null")]
    public void JournalEventCodec_RejectsNonStringTargetState(string jsonValue)
    {
        var payloadJson =
            "{\"event_type\":\"TransactionStateChanged\",\"tx_id\":\"tx-a\",\"sequence\":1,\"idempotency_key\":\"k\",\"target_state\":" +
            jsonValue + "}";
        var payload = Encoding.UTF8.GetBytes(payloadJson);

        Assert.Throws<InvalidDataException>(() =>
            JournalEventCodec.DecodeAndValidate(payload, 1));
    }

    [Fact]
    public void JournalReplay_AttachesWalSequenceWithoutWrappingOriginalException()
    {
        using var storage = new TestWalStorage();
        var wal = new AppendOnlyWal(storage);
        wal.AppendJson(Payload(1, "tx-a", "prepare", "Prepared"));
        wal.AppendJson(Payload(2, "tx-a", "abort", "Aborted"));
        wal.AppendJson(Payload(3, "tx-a", "invalid-commit", "Committed"));

        var exception = Assert.Throws<InvalidOperationException>(() =>
            JournalReplay.Replay(storage));

        Assert.Contains("Invalid transition", exception.Message);
        Assert.Equal(3UL, exception.Data["WalSequence"]);
    }

    private static TransactionEvent Event(
        string txId,
        ulong sequence,
        string key,
        TransactionState state,
        string eventType = TransactionStateMachine.SupportedEventType) =>
        new(eventType, txId, sequence, key, state);

    private static byte[] Payload(ulong sequence, string txId, string key, string state) =>
        Encoding.UTF8.GetBytes(
            $$"""{"event_type":"TransactionStateChanged","tx_id":"{{txId}}","sequence":{{sequence}},"idempotency_key":"{{key}}","target_state":"{{state}}"}""");

    private sealed class TestWalStorage : IWalStorage
    {
        private readonly MemoryStream _stream = new();

        public object SyncRoot { get; } = new();
        public long Length => _stream.Length;

        public int Read(long offset, Span<byte> destination)
        {
            _stream.Position = offset;
            return _stream.Read(destination);
        }

        public void Append(ReadOnlySpan<byte> data)
        {
            _stream.Position = _stream.Length;
            _stream.Write(data);
        }

        public void FlushToDisk() { }

        public void Dispose() => _stream.Dispose();
    }
}
