using System.Text.Json;
using System.Text.Json.Serialization;

namespace RokHud.Core.Contracts;

public enum Compensability
{
    ReversibleBySnapshot,
    ReversibleByPackage,
    NonReversibleManual
}

public enum JournalPhase
{
    Prepared,
    Flushed,
    Applied,
    Verified,
    ResultFlushed,
    Committed,
    Compensating,
    Compensated,
    Conflict
}

public enum FingerprintStatus
{
    Validated,
    NeedsRevalidation
}

public enum CompensationStrategy
{
    ProviderOperation,
    SnapshotRestore,
    PackageRestore
}

/// <summary>
/// A typed provider request. Caller identity is deliberately absent: the Broker
/// must derive it from the authenticated operating-system/IPC context.
/// </summary>
public sealed record ProviderRequest
{
    public required string ProviderId { get; init; }
    public required string OperationCode { get; init; }
    public required string ResourceScope { get; init; }
    public required string IdempotencyKey { get; init; }
    public IReadOnlyDictionary<string, string> Parameters { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>
/// Strict JSON boundary: unknown fields (including caller_identity) are rejected.
/// </summary>
public static class ProviderRequestCodec
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static ProviderRequest DeserializeStrict(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize<ProviderRequest>(json, Options)
            ?? throw new JsonException("Provider request payload cannot be null.");
    }
}

public sealed record StateEnvelope
{
    public required string Kind { get; init; }
    public required string SchemaVersion { get; init; }
    public required string Sha256 { get; init; }
    public required JsonElement Value { get; init; }
}

public sealed record CompensationSpec
{
    public required CompensationStrategy Strategy { get; init; }
    public required string ProviderId { get; init; }
    public required string OperationCode { get; init; }
    public IReadOnlyDictionary<string, string> Parameters { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>
/// Durable journal DTO. State capture and persistence are intentionally not
/// implemented by the Core Coordinator in this stage.
/// </summary>
public sealed record JournalStep
{
    public required string TransactionId { get; init; }
    public required string StepId { get; init; }
    public required string GenerationId { get; init; }
    public required string ProviderId { get; init; }
    public required string OperationCode { get; init; }
    public required string TargetResource { get; init; }
    public required StateEnvelope BeforeState { get; init; }
    public required StateEnvelope ExpectedState { get; init; }
    public required JournalPhase Phase { get; init; }
    public CompensationSpec? Compensation { get; init; }
    public required string IdempotencyKey { get; init; }
}

public sealed record InstallFingerprint
{
    public required string InstallationId { get; init; }
    public required string SystemVolumeId { get; init; }
    public required string WindowsEdition { get; init; }
    public required string Build { get; init; }
    public required DateTimeOffset InstallDateUtc { get; init; }
    public required string BaselineManifestSha256 { get; init; }
    public required FingerprintStatus Status { get; init; }
}

public sealed record OfflineProfileCheckReport
{
    // These are report fields, not proof. Recovery Runtime must perform each check itself.
    public required bool SidResolved { get; init; }
    public required bool ProfilePathExists { get; init; }
    public required bool NtUserDatExists { get; init; }
    public required bool HiveIntegrityChecked { get; init; }
}

public sealed record OfflineProfileTarget
{
    public required string Sid { get; init; }
    public required string ProfilePath { get; init; }
    public required string NtUserDatPath { get; init; }
    public required OfflineProfileCheckReport Checks { get; init; }
}
