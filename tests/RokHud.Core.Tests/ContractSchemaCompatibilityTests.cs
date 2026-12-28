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
        AssertValid("install-fingerprint.schema.json", InstallFingerprintJson());
        AssertValid("offline-profile-target.schema.json", OfflineProfileTargetJson());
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
    public void IntegerFields_AcceptMathematicallyIntegralJsonNumbers()
    {
        var provider = Mutate(ProviderRequestJson(), root =>
            root["resource_scope"]!["quota"] = JsonNode.Parse("1.0"));
        AssertValid("provider-request.schema.json", provider.ToJsonString());
        AssertBoundaryAccepts<ProviderRequest>(provider);

        var journal = Mutate(JournalStepJson(), root =>
            root["target_resource"]!["revision"] = JsonNode.Parse("1.0"));
        AssertValid("journal-step.schema.json", journal.ToJsonString());
        AssertBoundaryAccepts<JournalStep>(journal);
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
        Assert.Throws<JsonException>(() => ContractJson.Deserialize<ProviderRequest>(
            Mutate(ProviderRequestJson(), root => root["schema_version"] = "2.0").ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.Deserialize<ProviderRequest>(
            Mutate(ProviderRequestJson(), root => root["resource_scope"]!["user"] = new JsonArray("nested")).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.Deserialize<JournalStep>(
            Mutate(JournalStepJson(), root => root["before_state"]!["encoding"] = "xml").ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.Deserialize<JournalStep>(
            Mutate(JournalStepJson(), root => root["target_resource"]!["user"] = new JsonObject { ["x"] = 1 }).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.Deserialize<ProviderRequest>(
            Mutate(ProviderRequestJson(), root => root["resource_scope"]!["quota"] = 1.5m).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.Deserialize<ProviderRequest>(
            Mutate(ProviderRequestJson(), root => root["resource_scope"]!["quota"] = (JsonNode?)null).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.Deserialize<JournalStep>(
            Mutate(JournalStepJson(), root => root["target_resource"]!["revision"] = 1.5m).ToJsonString()));
        Assert.Throws<JsonException>(() => ContractJson.Deserialize<JournalStep>(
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

    private static void AssertBoundaryAccepts<T>(JsonObject instance)
    {
        var exception = Record.Exception(() => ContractJson.Deserialize<T>(instance.ToJsonString()));
        Assert.Null(exception);
    }

    private static JsonObject Mutate(string json, Action<JsonObject> mutation)
    {
        var node = JsonNode.Parse(json)?.AsObject()
            ?? throw new InvalidOperationException("Expected a JSON object.");
        mutation(node);
        return node;
    }

    private static string ProviderRequestJson() => ContractJson.Serialize(new ProviderRequest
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

    private static string JournalStepJson() => ContractJson.Serialize(new JournalStep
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

    private static string InstallFingerprintJson() => ContractJson.Serialize(new InstallFingerprint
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

    private static string OfflineProfileTargetJson() => ContractJson.Serialize(new OfflineProfileTarget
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
