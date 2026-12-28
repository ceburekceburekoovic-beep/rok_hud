using System.Collections.ObjectModel;

namespace RokHud.Core.Journal;

public enum TransactionState
{
    Prepared,
    Committed,
    Aborted,
    Compensated
}

public sealed record TransactionEvent(
    string EventType,
    string TxId,
    ulong Sequence,
    string IdempotencyKey,
    TransactionState TargetState);

public sealed record TransitionOutcome(
    bool Applied,
    bool IsDuplicate,
    TransactionState CurrentState);

/// <summary>
/// Rebuilds transaction state from a globally ordered event stream.
/// A repeated idempotency key is accepted only when its event identity matches.
/// </summary>
public sealed class TransactionStateMachine
{
    public const string SupportedEventType = "TransactionStateChanged";

    private readonly Dictionary<string, TransactionState> _states = new(StringComparer.Ordinal);
    private readonly ReadOnlyDictionary<string, TransactionState> _readOnlyStates;
    private readonly Dictionary<(string TxId, string IdempotencyKey), EventIdentity> _seenKeys = [];
    private ulong _expectedSequence;

    private sealed record EventIdentity(string EventType, TransactionState TargetState);

    public TransactionStateMachine(ulong expectedSequence = 1)
    {
        if (expectedSequence == 0)
            throw new ArgumentOutOfRangeException(nameof(expectedSequence), "Sequence numbers start at 1.");

        _expectedSequence = expectedSequence;
        _readOnlyStates = new ReadOnlyDictionary<string, TransactionState>(_states);
    }

    public IReadOnlyDictionary<string, TransactionState> States => _readOnlyStates;

    public int Count => _states.Count;

    public ulong ExpectedSequence => _expectedSequence;

    public TransitionOutcome Apply(TransactionEvent ev)
    {
        ArgumentNullException.ThrowIfNull(ev);

        if (!string.Equals(ev.EventType, SupportedEventType, StringComparison.Ordinal))
            throw new InvalidOperationException($"Unsupported event type '{ev.EventType}'.");

        if (string.IsNullOrWhiteSpace(ev.TxId))
            throw new ArgumentException("Transaction id is required.", nameof(ev));

        if (string.IsNullOrWhiteSpace(ev.IdempotencyKey))
            throw new ArgumentException("Idempotency key is required.", nameof(ev));

        if (ev.Sequence != _expectedSequence)
            throw new InvalidOperationException(
                $"Expected sequence {_expectedSequence}, got {ev.Sequence}.");

        // A record at UInt64.MaxValue cannot be followed by a representable next sequence.
        // Reject it before changing any state.
        if (ev.Sequence == ulong.MaxValue)
            throw new InvalidOperationException("Sequence number exhausted.");

        if (!Enum.IsDefined(ev.TargetState))
            throw new InvalidOperationException($"Unsupported transaction state '{ev.TargetState}'.");

        var key = (ev.TxId, ev.IdempotencyKey);
        var identity = new EventIdentity(ev.EventType, ev.TargetState);

        if (_seenKeys.TryGetValue(key, out var previousIdentity))
        {
            if (previousIdentity != identity)
                throw new InvalidOperationException(
                    $"Idempotency key '{ev.IdempotencyKey}' for transaction '{ev.TxId}' was reused with different event content.");

            // A duplicate may refer to an older state. Do not compare it with or
            // overwrite the transaction's current state.
            var currentState = _states[ev.TxId];
            _expectedSequence = ev.Sequence + 1;
            return new TransitionOutcome(Applied: false, IsDuplicate: true, currentState);
        }

        if (!_states.TryGetValue(ev.TxId, out var current))
        {
            if (ev.TargetState != TransactionState.Prepared)
                throw new InvalidOperationException(
                    $"Transaction '{ev.TxId}' cannot start in state {ev.TargetState}.");

            _states.Add(ev.TxId, TransactionState.Prepared);
            _seenKeys.Add(key, identity);
            _expectedSequence = ev.Sequence + 1;
            return new TransitionOutcome(Applied: true, IsDuplicate: false, TransactionState.Prepared);
        }

        if (!IsAllowedTransition(current, ev.TargetState))
            throw new InvalidOperationException(
                $"Invalid transition for '{ev.TxId}': {current} -> {ev.TargetState}.");

        _states[ev.TxId] = ev.TargetState;
        _seenKeys.Add(key, identity);
        _expectedSequence = ev.Sequence + 1;
        return new TransitionOutcome(Applied: true, IsDuplicate: false, ev.TargetState);
    }

    private static bool IsAllowedTransition(TransactionState current, TransactionState next) =>
        (current, next) switch
        {
            (TransactionState.Prepared, TransactionState.Committed) => true,
            (TransactionState.Prepared, TransactionState.Aborted) => true,
            (TransactionState.Committed, TransactionState.Compensated) => true,
            _ => false
        };
}
