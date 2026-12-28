using System.Globalization;
using System.Numerics;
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

public sealed record StateEnvelope
{
    public required string Kind { get; init; }
    public required string Encoding { get; init; }
    public required string SchemaVersion { get; init; }
    public required string Sha256 { get; init; }
    public required JsonElement Value { get; init; }
}

public sealed record WireCompensationSpec
{
    public required CompensationStrategy Strategy { get; init; }
    public required string ProviderId { get; init; }

    [JsonPropertyName("op_code")]
    public required string OperationCode { get; init; }

    [JsonPropertyName("params")]
    public required JsonElement Parameters { get; init; }
}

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

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? CreatedAtUtc { get; init; }
}

public sealed record WindowsVolumeEvidence
{
    public required string VolumeGuid { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PartitionGuid { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FilesystemLabel { get; init; }
}

public sealed record InstallFingerprintEvidence
{
    public required WindowsVolumeEvidence WindowsVolume { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? InstallationImageSampleSha256 { get; init; }

    public required string WindowsEdition { get; init; }
    public required string WindowsBuild { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? InstallDateUtc { get; init; }

    public required string BaselineManifestSha256 { get; init; }
}

public sealed record FingerprintRevalidation
{
    public required FingerprintStatus Status { get; init; }
    public required IReadOnlyList<RevalidationSignal> Signals { get; init; }
    public required DateTimeOffset CheckedAtUtc { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Notes { get; init; }
}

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

/// <summary>
/// Structural JSON boundary for the four v1 wire contracts. This enforces a
/// limited set of structural invariants, not every constraint in the JSON Schemas.
/// Callers that require full contract conformance must validate against the
/// corresponding Draft 2020-12 schema before treating the payload as authorized.
/// </summary>
public static class ContractJson
{
    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();

    public static string SerializeStructural<T>(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var json = JsonSerializer.Serialize(value, SerializerOptions);
        ValidateStructuralInvariants<T>(json);
        return json;
    }

    public static T DeserializeStructural<T>(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        ValidateStructuralInvariants<T>(json);
        return JsonSerializer.Deserialize<T>(json, SerializerOptions)
            ?? throw new JsonException($"JSON payload for {typeof(T).Name} cannot be null.");
    }

    private static void ValidateStructuralInvariants<T>(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (typeof(T) == typeof(ProviderRequest))
        {
            RequireSchemaVersion(root);
            RequireObject(root, "payload");
            RequireScalarObject(root, "resource_scope");
        }
        else if (typeof(T) == typeof(JournalStep))
        {
            RequireSchemaVersion(root);
            RequireScalarObject(root, "target_resource");
            RequireStateEnvelope(root, "before_state");
            RequireStateEnvelope(root, "expected_state");
        }
        else if (typeof(T) == typeof(InstallFingerprint) ||
                 typeof(T) == typeof(OfflineProfileTarget))
        {
            RequireSchemaVersion(root);
        }
    }

    private static void RequireSchemaVersion(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schema_version", out var version) ||
            version.ValueKind != JsonValueKind.String ||
            version.GetString() != "1.0")
        {
            throw new JsonException("schema_version must be exactly '1.0'.");
        }
    }

    private static void RequireStateEnvelope(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var envelope) ||
            envelope.ValueKind != JsonValueKind.Object ||
            !envelope.TryGetProperty("encoding", out var encoding) ||
            encoding.ValueKind != JsonValueKind.String ||
            encoding.GetString() != "json")
        {
            throw new JsonException($"{propertyName}.encoding must be exactly 'json'.");
        }

        if (!envelope.TryGetProperty("schema_version", out var version) ||
            version.ValueKind != JsonValueKind.String ||
            string.IsNullOrEmpty(version.GetString()) ||
            version.GetString()!.Length > 32)
        {
            throw new JsonException($"{propertyName}.schema_version must contain 1 to 32 characters.");
        }
    }

    private static void RequireObject(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var value) ||
            value.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException($"{propertyName} must be a JSON object.");
        }
    }

    private static void RequireScalarObject(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var value) ||
            value.ValueKind != JsonValueKind.Object ||
            !value.EnumerateObject().Any())
        {
            throw new JsonException($"{propertyName} must be a non-empty JSON object.");
        }

        foreach (var property in value.EnumerateObject())
        {
            var kind = property.Value.ValueKind;
            var valid = kind is JsonValueKind.String or JsonValueKind.True or JsonValueKind.False ||
                        (kind == JsonValueKind.Number && IsJsonInteger(property.Value));
            if (!valid)
            {
                throw new JsonException(
                    $"{propertyName}.{property.Name} must be a string, integer, or boolean scalar.");
            }
        }
    }

    private static bool IsJsonInteger(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number)
            return false;

        if (value.TryGetInt64(out _))
            return true;

        // JSON Schema's "integer" is mathematical: 1.0 and 1e2 are integers,
        // while 1.5 is not. Preserve that meaning without accepting null/float values.
        if (value.TryGetDecimal(out var decimalValue))
            return decimal.Truncate(decimalValue) == decimalValue;

        return BigInteger.TryParse(
            value.GetRawText(),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out _);
    }

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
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
                throw new JsonException("Fingerprint status must be a string.");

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
    /// <summary>Deserializes after structural checks only; it does not validate the full provider-request schema.</summary>
    public static ProviderRequest DeserializeStructural(string json) =>
        ContractJson.DeserializeStructural<ProviderRequest>(json);
}
