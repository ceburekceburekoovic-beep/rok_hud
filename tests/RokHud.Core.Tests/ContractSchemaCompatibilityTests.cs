using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using RokHud.Core.Contracts;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class ContractSchemaCompatibilityTests
{
    private static readonly string SchemaDirectory =
        Path.Combine(AppContext.BaseDirectory, "schemas");

    // Json.Schema registers each schema's $id globally. Load each document once
    // and reuse it across tests to avoid duplicate-registration failures.
    private static readonly IReadOnlyDictionary<string, JsonSchema> Schemas = LoadSchemas();

    [Fact]
    public void AllWireDtos_ValidateAgainstTheirActualDraft202012Schemas()
    {
        AssertValid("provider-request.schema.json", ProviderRequestJson());
        var journalStepJson = JournalStepJson();
        using (var journalDocument = JsonDocument.Parse(journalStepJson))
        {
            Assert.False(journalDocument.RootElement.TryGetProperty("created_at_utc", out _));
        }
        AssertValid("journal-step.schema.json", journalStepJson);

        var fingerprintJson = InstallFingerprintJson();
        using (var fingerprintDocument = JsonDocument.Parse(fingerprintJson))
        {
            var root = fingerprintDocument.RootElement;
            Assert.False(root.GetProperty("evidence").TryGetProperty("installation_image_sample_sha256", out _));
            Assert.False(root.GetProperty("evidence").TryGetProperty("install_date_utc", out _));
            Assert.False(root.GetProperty("evidence").GetProperty("windows_volume").TryGetProperty("partition_guid", out _));
            Assert.False(root.GetProperty("revalidation").TryGetProperty("notes", out _));
        }
        AssertValid("install-fingerprint.schema.json", fingerprintJson);
        AssertValid("offline-profile-target.schema.json", OfflineProfileTargetJson());
    }

    [Fact]
    public void JournalStep_RoundTripsExplicitNullCompensationSpec()
    {
        var json = Mutate(JournalStepJson(), root => root["compensation_spec"] = null).ToJsonString();

        var deserialized = ContractJson.DeserializeStructural<JournalStep>(json);

        Assert.Null(deserialized.CompensationSpec);
        using var roundTrip = JsonDocument.Parse(ContractJson.SerializeStructural(deserialized));
        Assert.Equal(JsonValueKind.Null, roundTrip.RootElement.GetProperty("compensation_spec").ValueKind);
    }

    [Fact]
    public void ProviderRequestSchema_RejectsInvalidIdentifierAndTokenConstraints()
    {
        AssertInvalid("provider-request.schema.json",
            Mutate(ProviderRequestJson(), root => root["provider_id"] = "Invalid Provider"));
        AssertInvalid("provider-request.schema.json",
            Mutate(ProviderRequestJson(), root => root["session_token"] = "short"));
        AssertInvalid("provider-request.schema.json",
            Mutate(ProviderRequestJson(), root => root["nonce"] = "short"));
        AssertInvalid("provider-request.schema.json",
            Mutate(ProviderRequestJson(), root => root["op_code"] = "set-theme"));
    }

    [Fact]
    public void JournalStep_DeserializesMissingOptionalTimestampAsNull()
    {
        var json = JournalStepJson();
        var roundTrip = ContractJson.DeserializeStructural<JournalStep>(json);

        Assert.Null(roundTrip.CreatedAtUtc);
        Assert.DoesNotContain("created_at_utc", ContractJson.SerializeStructural(roundTrip), StringComparison.Ordinal);
    }

    [Fact]
    public void InstallFingerprint_RoundTripKeepsMissingNotesAbsentAndPreservesDefaultValues()
    {
        var originalJson = InstallFingerprintJson();
        var fingerprint = ContractJson.DeserializeStructural<InstallFingerprint>(originalJson);

        Assert.Null(fingerprint.Revalidation.Notes);

        var roundTripJson = ContractJson.SerializeStructural(fingerprint);
        using var roundTripDocument = JsonDocument.Parse(roundTripJson);
        var root = roundTripDocument.RootElement;

        Assert.False(root.GetProperty("revalidation").TryGetProperty("notes", out _));

        // Null-only omission must not suppress meaningful default values.
        var checks = new OfflineProfileChecks
        {
            SidMatchesProfileList = false,
            ProfileDirectoryExists = false,
            PathWithinTargetVolume = true,
            NoUnsafeReparseEscape = false,
            NtUserDatExists = false,
            NtUserDatIsRegularFile = true,
            IntegrityVerified = false
        };
        var checksJson = ContractJson.SerializeStructural(new OfflineProfileTarget
        {
            SchemaVersion = "1.0",
            InstallationId = Guid.NewGuid(),
            Sid = "S-1-5-21-1-2-3-1001",
            ProfileListKey = "S-1-5-21-1-2-3-1001",
            ProfileImagePath = @"D:\Users\Test",
            ResolvedProfilePath = @"D:\Users\Test",
            NtUserDat = @"D:\Users\Test\NTUSER.DAT",
            Checks = checks
        });

        using var checksDocument = JsonDocument.Parse(checksJson);
        var serializedChecks = checksDocument.RootElement.GetProperty("checks");
        Assert.False(serializedChecks.GetProperty("sid_matches_profile_list").GetBoolean());
        Assert.False(serializedChecks.GetProperty("profile_directory_exists").GetBoolean());
        Assert.False(serializedChecks.GetProperty("no_unsafe_reparse_escape").GetBoolean());
        Assert.False(serializedChecks.GetProperty("ntuser_dat_exists").GetBoolean());
        Assert.False(serializedChecks.GetProperty("integrity_verified").GetBoolean());
    }

    [Fact]
    public void IntegerFields_AcceptMathematicallyIntegralJsonNumbersAndRoundTrip()
    {
        var provider = Mutate(ProviderRequestJson(), root =>
            root["resource_scope"]!["quota"] = JsonNode.Parse("1.0"));
        AssertValid("provider-request.schema.json", provider.ToJsonString());
        var providerRoundTrip = ContractJson.DeserializeStructural<ProviderRequest>(provider.ToJsonString());
        Assert.Equal(JsonValueKind.Number, providerRoundTrip.ResourceScope["quota"].ValueKind);
        Assert.Equal(1m, providerRoundTrip.ResourceScope["quota"].GetDecimal());
        Assert.Contains("\"quota\":1", ContractJson.SerializeStructural(providerRoundTrip), StringComparison.Ordinal);

        var journal = Mutate(JournalStepJson(), root =>
            root["target_resource"]!["revision"] = JsonNode.Parse("1.0"));
        AssertValid("journal-step.schema.json", journal.ToJsonString());
        var journalRoundTrip = ContractJson.DeserializeStructural<JournalStep>(journal.ToJsonString());
        Assert.Equal(JsonValueKind.Number, journalRoundTrip.TargetResource["revision"].ValueKind);
        Assert.Equal(1m, journalRoundTrip.TargetResource["revision"].GetDecimal());
        Assert.Contains("\"revision\":1", ContractJson.SerializeStructural(journalRoundTrip), StringComparison.Ordinal);
    }

    [Fact]
    public void ProviderRequest_RejectsWrongVersionAndNestedResourceScope()
    {
        AssertInvalid("provider-request.schema.json",
            Mutate(ProviderRequestJson(), root => root["schema_version"] = "2.0"));
        AssertInvalid("provider-request.schema.json",
            Mutate(ProviderRequestJson(), root => root["resource_scope"]!["user"] = new JsonObject
            {
                ["name"] = "current"
            }));
        AssertInvalid("provider-request.schema.json",
            Mutate(ProviderRequestJson(), root => root["payload"] = new JsonArray("not", "an", "object")));
        AssertInvalid("provider-request.schema.json",
            Mutate(ProviderRequestJson(), root => root["resource_scope"]!["quota"] = 1.5m));
        AssertInvalid("provider-request.schema.json",
            Mutate(ProviderRequestJson(), root => root["resource_scope"]!["quota"] = (JsonNode?)null));
    }

    [Fact]
    public void JournalStep_RejectsWrongVersionEncodingAndNestedTargetResource()
    {
        AssertInvalid("journal-step.schema.json",
            Mutate(JournalStepJson(), root => root["schema_version"] = "2.0"));
        AssertInvalid("journal-step.schema.json",
            Mutate(JournalStepJson(), root => root["before_state"]!["encoding"] = "xml"));
        AssertInvalid("journal-step.schema.json",
            Mutate(JournalStepJson(), root => root["target_resource"]!["user"] = new JsonObject
            {
                ["name"] = "current"
            }));
        AssertInvalid("journal-step.schema.json",
            Mutate(JournalStepJson(), root => root["phase"] = "unknown"));
        AssertInvalid("journal-step.schema.json",
            Mutate(JournalStepJson(), root => root["target_resource"]!["revision"] = 1.5m));
        AssertInvalid("journal-step.schema.json",
            Mutate(JournalStepJson(), root => root["target_resource"]!["revision"] = (JsonNode?)null));
    }

    [Fact]
    public void FingerprintAndOfflineTarget_ValidateVersionAndEnumContracts()
    {
        AssertInvalid("install-fingerprint.schema.json",
            Mutate(InstallFingerprintJson(), root => root["schema_version"] = "2.0"));
        AssertInvalid("install-fingerprint.schema.json",
            Mutate(InstallFingerprintJson(), root =>
                root["revalidation"]!["status"] = "needs_revalidation"));
        AssertInvalid("offline-profile-target.schema.json",
            Mutate(OfflineProfileTargetJson(), root => root["schema_version"] = "2.0"));
    }

    [Fact]
    public void ContractJson_RejectsInvalidBoundaryValuesBeforeDeserialization()
    {
        Assert.Throws<JsonException>(() => ContractJson.DeserializeStructural<ProviderRequest>(
            Mutate(ProviderRequestJson(), root => root["schema_version"] = "2.0").ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.DeserializeStructural<ProviderRequest>(
            Mutate(ProviderRequestJson(), root => root["resource_scope"]!["user"] = new JsonArray("nested")).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.DeserializeStructural<JournalStep>(
            Mutate(JournalStepJson(), root => root["before_state"]!["encoding"] = "xml").ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.DeserializeStructural<JournalStep>(
            Mutate(JournalStepJson(), root => root["target_resource"]!["user"] = new JsonObject { ["x"] = 1 }).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.DeserializeStructural<ProviderRequest>(
            Mutate(ProviderRequestJson(), root => root["resource_scope"]!["quota"] = 1.5m).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.DeserializeStructural<ProviderRequest>(
            Mutate(ProviderRequestJson(), root => root["resource_scope"]!["quota"] = (JsonNode?)null).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.DeserializeStructural<JournalStep>(
            Mutate(JournalStepJson(), root => root["target_resource"]!["revision"] = 1.5m).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.DeserializeStructural<JournalStep>(
            Mutate(JournalStepJson(), root => root["target_resource"]!["revision"] = (JsonNode?)null).ToJsonString()));
    }

    private static void AssertValid(string schemaName, string json)
    {
        var schema = Schemas[schemaName];
        using var document = JsonDocument.Parse(json);
        var result = schema.Evaluate(document.RootElement,
            new EvaluationOptions { RequireFormatValidation = true });
        Assert.True(result.IsValid, $"{schemaName}: {result}");
    }

    private static void AssertInvalid(string schemaName, JsonObject instance)
    {
        var schema = Schemas[schemaName];
        using var document = JsonDocument.Parse(instance.ToJsonString());
        var result = schema.Evaluate(document.RootElement,
            new EvaluationOptions { RequireFormatValidation = true });
        Assert.False(result.IsValid, $"{schemaName} unexpectedly accepted {instance}");
    }

    private static IReadOnlyDictionary<string, JsonSchema> LoadSchemas()
    {
        var names = new[]
        {
            "provider-request.schema.json",
            "journal-step.schema.json",
            "install-fingerprint.schema.json",
            "offline-profile-target.schema.json"
        };

        return names.ToDictionary(
            name => name,
            name => JsonSchema.FromFile(Path.Combine(SchemaDirectory, name)));
    }

    private static JsonObject Mutate(string json, Action<JsonObject> mutation)
    {
        var node = JsonNode.Parse(json)?.AsObject()
            ?? throw new InvalidOperationException("Expected a JSON object.");
        mutation(node);
        return node;
    }

    private static string ProviderRequestJson() => ContractJson.SerializeStructural(new ProviderRequest
    {
        SchemaVersion = "1.0",
        RequestId = Guid.NewGuid(),
        SessionToken = new string('s', 32),
        Nonce = new string('n', 16),
        ProviderId = "appearance",
        OperationCode = "SET_THEME",
        ResourceScope = new Dictionary<string, JsonElement>
        {
            ["user"] = JsonSerializer.SerializeToElement("current")
        },
        Payload = JsonSerializer.SerializeToElement(new { theme_id = "dark" })
    });

    private static string JournalStepJson() => ContractJson.SerializeStructural(new JournalStep
    {
        SchemaVersion = "1.0",
        TransactionId = Guid.NewGuid(),
        StepId = Guid.NewGuid(),
        GenerationId = Guid.NewGuid(),
        ProviderId = "appearance",
        OperationCode = "SET_THEME",
        TargetResource = new Dictionary<string, JsonElement>
        {
            ["user"] = JsonSerializer.SerializeToElement("current")
        },
        BeforeState = State("before"),
        ExpectedState = State("after"),
        Phase = JournalPhase.Prepared,
        Compensability = Compensability.ReversibleByPackage,
        CompensationSpec = new WireCompensationSpec
        {
            Strategy = CompensationStrategy.PackageRestore,
            ProviderId = "appearance",
            OperationCode = "RESTORE_THEME",
            Parameters = JsonSerializer.SerializeToElement(new { package_id = "default" })
        },
        IdempotencyKey = "idempotency-key-123456"
    });

    private static StateEnvelope State(string value) => new()
    {
        Kind = "theme-state",
        Encoding = "json",
        SchemaVersion = "1.0",
        Sha256 = new string('a', 64),
        Value = JsonSerializer.SerializeToElement(new { value })
    };

    private static string InstallFingerprintJson() => ContractJson.SerializeStructural(new InstallFingerprint
    {
        SchemaVersion = "1.0",
        InstallationId = Guid.NewGuid(),
        Evidence = new InstallFingerprintEvidence
        {
            WindowsVolume = new WindowsVolumeEvidence
            {
                VolumeGuid = @"\\?\Volume{sample}\",
                PartitionGuid = null,
                FilesystemLabel = "Windows"
            },
            InstallationImageSampleSha256 = null,
            WindowsEdition = "Windows 11 Pro",
            WindowsBuild = "26100",
            InstallDateUtc = null,
            BaselineManifestSha256 = new string('b', 64)
        },
        Revalidation = new FingerprintRevalidation
        {
            Status = FingerprintStatus.NeedsRevalidation,
            Signals = [RevalidationSignal.PossibleDiskClone],
            CheckedAtUtc = DateTimeOffset.Parse("2026-12-27T18:00:00Z")
        }
    });

    private static string OfflineProfileTargetJson() => ContractJson.SerializeStructural(new OfflineProfileTarget
    {
        SchemaVersion = "1.0",
        InstallationId = Guid.NewGuid(),
        Sid = "S-1-5-21-1-2-3-1001",
        ProfileListKey = "S-1-5-21-1-2-3-1001",
        ProfileImagePath = @"D:\Users\Test",
        ResolvedProfilePath = @"D:\Users\Test",
        NtUserDat = @"D:\Users\Test\NTUSER.DAT",
        Checks = new OfflineProfileChecks
        {
            SidMatchesProfileList = true,
            ProfileDirectoryExists = true,
            PathWithinTargetVolume = true,
            NoUnsafeReparseEscape = true,
            NtUserDatExists = true,
            NtUserDatIsRegularFile = true,
            IntegrityVerified = true
        }
    });
}
