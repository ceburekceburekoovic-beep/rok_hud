using System.Text.Json;
using System.Text.Json.Serialization;

namespace RokHud.Core.Journal;

/// <summary>Strict JSON codec for the version-1 transaction event payload.</summary>
public static class JournalEventCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32
    };

    public static TransactionEvent DecodeAndValidate(ReadOnlySpan<byte> utf8Json, ulong expectedWalSequence)
    {
        try
        {
            EnsureNoDuplicateObjectProperties(utf8Json);

            var envelope = JsonSerializer.Deserialize<TransactionEventEnvelope>(utf8Json, Options)
                ?? throw new InvalidDataException("WAL event payload is null.");

            if (!string.Equals(
                    envelope.EventType,
                    TransactionStateMachine.SupportedEventType,
                    StringComparison.Ordinal))
                throw new InvalidDataException($"Unsupported event_type '{envelope.EventType}'.");

            if (string.IsNullOrWhiteSpace(envelope.TxId))
                throw new InvalidDataException("Missing or empty tx_id.");

            if (string.IsNullOrWhiteSpace(envelope.IdempotencyKey))
                throw new InvalidDataException("Missing or empty idempotency_key.");

            if (envelope.Sequence != expectedWalSequence)
                throw new InvalidDataException(
                    $"WAL record sequence {expectedWalSequence} does not match event sequence {envelope.Sequence}.");

            var targetState = envelope.TargetState switch
            {
                "Prepared" => TransactionState.Prepared,
                "Committed" => TransactionState.Committed,
                "Aborted" => TransactionState.Aborted,
                "Compensated" => TransactionState.Compensated,
                _ => throw new InvalidDataException(
                    $"Unsupported target_state '{envelope.TargetState}'.")
            };

            return new TransactionEvent(
                envelope.EventType,
                envelope.TxId,
                envelope.Sequence,
                envelope.IdempotencyKey,
                targetState);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("WAL transaction event is not valid strict JSON.", ex);
        }
    }

    private static void EnsureNoDuplicateObjectProperties(ReadOnlySpan<byte> utf8Json)
    {
        var reader = new Utf8JsonReader(
            utf8Json,
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32 });
        var seenStack = new Stack<HashSet<string>>();

        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    seenStack.Push(new HashSet<string>(StringComparer.Ordinal));
                    break;

                case JsonTokenType.EndObject:
                    if (seenStack.Count == 0)
                        throw new InvalidDataException("Unexpected JSON object terminator.");
                    seenStack.Pop();
                    break;

                case JsonTokenType.PropertyName:
                    if (seenStack.Count == 0)
                        throw new InvalidDataException("JSON property is outside an object.");

                    var name = reader.GetString()
                        ?? throw new InvalidDataException("JSON property name is null.");
                    if (!seenStack.Peek().Add(name))
                        throw new InvalidDataException($"Duplicate JSON property '{name}'.");
                    break;
            }
        }

        if (seenStack.Count != 0)
            throw new InvalidDataException("JSON object is incomplete.");
    }

    private sealed record TransactionEventEnvelope(
        [property: JsonPropertyName("event_type")] string EventType,
        [property: JsonPropertyName("tx_id")] string TxId,
        [property: JsonPropertyName("sequence")] ulong Sequence,
        [property: JsonPropertyName("idempotency_key")] string IdempotencyKey,
        [property: JsonPropertyName("target_state")] string TargetState);
}
