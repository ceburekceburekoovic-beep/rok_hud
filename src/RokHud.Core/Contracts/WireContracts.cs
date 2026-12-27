using System.Text.Json;
using System.Text.Json.Serialization;

namespace RokHud.Core.Contracts;

public enum FingerprintStatus
{
    Valid,
    NeedsRevalidation,
    Invalid
}

public enum RevalidationSignal
{
    FingerprintMismatch,
    PossibleDiskClone,
    SystemVolumeChanged,
    PartitionChanged,
    InstallDateChanged,
    BaselineIntegrityFailed,
    ConfigurationDrift,
    EvidenceIncomplete
}

/// <summary>
/// Exact .NET representation of contracts/schemas/provider-request.schema.json.
/// Caller identity is intentionally absent; Broker derives it from OS/IPC context.
/// </summary>
public sealed record ProviderRequest
{
    public required string SchemaVersion { get; init; }
    public required Guid RequestId { get; init; }
    public required string SessionToken { get; init; }
    public required string Nonce { get; init; }
    public required string ProviderId { get; init; }

    [JsonPropertyName("op_code")]
    public required string OperationCode { get; init; }

    public required IReadOnlyDictionary<string, JsonElement> ResourceScope { get; init; }
    public required JsonElement Payload { get; init; }
}

/// <summary>Exact representation of the state_envelope definition in journal-step.schema.json.</summary>
public sealed record StateEnvelope
{
    public required string Kind { get; init; }
    public required string Encoding { get; init; }
    public required string SchemaVersion { get; init; }
    public required string Sha256 { get; init; }
    public required JsonElement Value { get; init; }
}

/// <summary>Exact representation of compensation_spec in journal-step.schema.json.</summary>
public sealed record WireCompensationSpec
{
    public required CompensationStrategy Strategy { get; init; }
    public required string ProviderId { get; init; }

    [JsonPropertyName("op_code")]
    public required string OperationCode { get; init; }

    [JsonPropertyName("params")]
    public required JsonElement Parameters { get; init; }
}

/// <summary>Exact representation of contracts/schemas/journal-step.schema.json.</summary>
public sealed record JournalStep
{
    public required string SchemaVersion { get; init; }

    [JsonPropertyName("tx_id")]
    public required Guid TransactionId { get; init; }

    public required Guid StepId { get; init; }
    public required Guid GenerationId { get; init; }
    public required string ProviderId { get; init; }

    [JsonPropertyName("op_code")]
    public required string OperationCode { get; init; }

    public required IReadOnlyDictionary<string, JsonElement> TargetResource { get; init; }
    public required StateEnvelope BeforeState { get; init; }
    public required StateEnvelope ExpectedState { get; init; }
    public required JournalPhase Phase { get; init; }
    public required Compensability Compensability { get; init; }

    [JsonPropertyName("compensation_spec")]
    public required WireCompensationSpec? CompensationSpec { get; init; }

    public required string IdempotencyKey { get; init; }
    public DateTimeOffset? CreatedAtUtc { get; init; }
}

public sealed record WindowsVolumeEvidence
{
    public required string VolumeGuid { get; init; }
    public string? PartitionGuid { get; init; }
    public string? FilesystemLabel { get; init; }
}

public sealed record InstallFingerprintEvidence
{
    public required WindowsVolumeEvidence WindowsVolume { get; init; }
    public string? InstallationImageSampleSha256 { get; init; }
    public required string WindowsEdition { get; init; }
    public required string WindowsBuild { get; init; }
    public DateTimeOffset? InstallDateUtc { get; init; }
    public required string BaselineManifestSha256 { get; init; }
}

public sealed record FingerprintRevalidation
{
    public required FingerprintStatus Status { get; init; }
    public required IReadOnlyList<RevalidationSignal> Signals { get; init; }
    public required DateTimeOffset CheckedAtUtc { get; init; }
    public string? Notes { get; init; }
}

/// <summary>Exact representation of contracts/schemas/install-fingerprint.schema.json.</summary>
public sealed record InstallFingerprint
{
    public required string SchemaVersion { get; init; }
    public required Guid InstallationId { get; init; }
    public required InstallFingerprintEvidence Evidence { get; init; }
    public required FingerprintRevalidation Revalidation { get; init; }
}

public sealed record OfflineProfileChecks
{
    public required bool SidMatchesProfileList { get; init; }
    public required bool ProfileDirectoryExists { get; init; }
    public required bool PathWithinTargetVolume { get; init; }
    public required bool NoUnsafeReparseEscape { get; init; }
    [JsonPropertyName("ntuser_dat_exists")]
    public required bool NtUserDatExists { get; init; }

    [JsonPropertyName("ntuser_dat_is_regular_file")]
    public required bool NtUserDatIsRegularFile { get; init; }
    public required bool IntegrityVerified { get; init; }
}

/// <summary>
/// Report fields only; Recovery Runtime must independently execute and verify every check.
/// </summary>
public sealed record OfflineProfileTarget
{
    public required string SchemaVersion { get; init; }
    public required Guid InstallationId { get; init; }
    public required string Sid { get; init; }
    public required string ProfileListKey { get; init; }
    public required string ProfileImagePath { get; init; }
    public required string ResolvedProfilePath { get; init; }

    [JsonPropertyName("ntuser_dat")]
    public required string NtUserDat { get; init; }

    public required OfflineProfileChecks Checks { get; init; }
}

public static class ContractJson
{
    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();

    public static string Serialize<T>(T value) =>
        JsonSerializer.Serialize(value, SerializerOptions);

    public static T Deserialize<T>(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize<T>(json, SerializerOptions)
            ?? throw new JsonException($"JSON payload for {typeof(T).Name} cannot be null.");
    }

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };

        options.Converters.Add(new JsonStringEnumConverter<Compensability>(
            JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
        options.Converters.Add(new JsonStringEnumConverter<JournalPhase>(
            allowIntegerValues: false));
        options.Converters.Add(new JsonStringEnumConverter<CompensationStrategy>(
            JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
        options.Converters.Add(new JsonStringEnumConverter<RevalidationSignal>(
            JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
        options.Converters.Add(new FingerprintStatusJsonConverter());

        return options;
    }

    private sealed class FingerprintStatusJsonConverter : JsonConverter<FingerprintStatus>
    {
        public override FingerprintStatus Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                throw new JsonException("Fingerprint status must be a string.");
            }

            return reader.GetString() switch
            {
                "valid" => FingerprintStatus.Valid,
                "NeedsRevalidation" => FingerprintStatus.NeedsRevalidation,
                "invalid" => FingerprintStatus.Invalid,
                _ => throw new JsonException("Unknown fingerprint revalidation status.")
            };
        }

        public override void Write(
            Utf8JsonWriter writer,
            FingerprintStatus value,
            JsonSerializerOptions options)
        {
            writer.WriteStringValue(value switch
            {
                FingerprintStatus.Valid => "valid",
                FingerprintStatus.NeedsRevalidation => "NeedsRevalidation",
                FingerprintStatus.Invalid => "invalid",
                _ => throw new JsonException("Unknown fingerprint revalidation status.")
            });
        }
    }
}

public static class ProviderRequestCodec
{
    public static ProviderRequest DeserializeStrict(string json) =>
        ContractJson.Deserialize<ProviderRequest>(json);
}
