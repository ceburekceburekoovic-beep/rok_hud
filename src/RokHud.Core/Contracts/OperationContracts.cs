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

public enum CompensationStrategy
{
    ProviderOperation,
    SnapshotRestore,
    PackageRestore
}

/// <summary>
/// Internal planner input. This is not a Broker wire DTO.
/// </summary>
public sealed record ProviderOperationRequest
{
    public required string ProviderId { get; init; }
    public required string OperationCode { get; init; }
    public required string ResourceScope { get; init; }
    public required string IdempotencyKey { get; init; }
    public IReadOnlyDictionary<string, string> Parameters { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}

public sealed record CompensationSpec
{
    public required CompensationStrategy Strategy { get; init; }
    public required string ProviderId { get; init; }
    public required string OperationCode { get; init; }
    public IReadOnlyDictionary<string, string> Parameters { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}
