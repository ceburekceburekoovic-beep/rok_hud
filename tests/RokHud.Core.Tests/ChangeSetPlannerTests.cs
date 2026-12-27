using System.Text.Json;
using RokHud.Core.Contracts;
using RokHud.Core.Coordination;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class ChangeSetPlannerTests
{
    private readonly ChangeSetPlanner _planner = new();

    [Fact]
    public void Plan_OrdersDependencies_AndUsesCanonicalUuidStrings()
    {
        var plan = _planner.Plan(new ChangeSet
        {
            Operations =
            [
                Operation("second", dependsOn: ["first"]),
                Operation("first")
            ]
        });

        Assert.Equal(2, plan.Steps.Count);
        Assert.Equal("first", plan.Steps[0].LocalId);
        Assert.Equal("second", plan.Steps[1].LocalId);
        Assert.All(plan.Steps, step => Assert.Equal(plan.TransactionId, step.TransactionId));
        Assert.Equal(plan.Steps[0].StepId, Assert.Single(plan.Steps[1].DependsOnStepIds));
        Assert.All(plan.Steps, step =>
        {
            Assert.True(Guid.TryParseExact(step.StepId, "D", out _));
            Assert.Equal(step.Request.IdempotencyKey, step.IdempotencyKey);
        });
        Assert.True(Guid.TryParseExact(plan.TransactionId, "D", out _));
    }

    [Fact]
    public void Plan_RejectsDependencyCycles()
    {
        var changeSet = new ChangeSet
        {
            Operations =
            [
                Operation("first", dependsOn: ["second"]),
                Operation("second", dependsOn: ["first"])
            ]
        };

        var exception = Assert.Throws<ChangeSetValidationException>(() => _planner.Plan(changeSet));

        Assert.Contains(exception.Errors, error => error.Contains("cycle", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Plan_RejectsUnknownDependency()
    {
        var changeSet = new ChangeSet
        {
            Operations = [Operation("first", dependsOn: ["missing"])]
        };

        var exception = Assert.Throws<ChangeSetValidationException>(() => _planner.Plan(changeSet));

        Assert.Contains(exception.Errors, error => error.Contains("unknown operation", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Plan_RejectsNullDependencyAndConflictListsWithoutThrowingNullReference()
    {
        var operation = Operation("first") with
        {
            DependsOn = null!,
            ConflictsWith = null!
        };

        var exception = Assert.Throws<ChangeSetValidationException>(() =>
            _planner.Plan(new ChangeSet { Operations = [operation] }));

        Assert.Contains(exception.Errors, error => error.Contains("null dependency or conflict list", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Plan_RejectsConflictsDeclaredByEitherOperation()
    {
        var changeSet = new ChangeSet
        {
            Operations =
            [
                Operation("appearance"),
                Operation("power", conflictsWith: ["appearance"])
            ]
        };

        var exception = Assert.Throws<ChangeSetValidationException>(() => _planner.Plan(changeSet));

        Assert.Contains(exception.Errors, error => error.Contains("mutually conflicting", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Plan_RejectsDuplicateIdempotencyKeys()
    {
        var first = Operation("first");
        var second = Operation("second") with
        {
            Request = Operation("second").Request with { IdempotencyKey = first.Request.IdempotencyKey }
        };

        var exception = Assert.Throws<ChangeSetValidationException>(() =>
            _planner.Plan(new ChangeSet { Operations = [first, second] }));

        Assert.Contains(exception.Errors, error => error.Contains("Duplicate idempotency key", StringComparison.Ordinal));
    }

    [Fact]
    public void Plan_RejectsReversibleOperationWithIncompleteCompensation()
    {
        var operation = Operation("reversible") with
        {
            Compensation = new CompensationSpec
            {
                Strategy = CompensationStrategy.PackageRestore,
                ProviderId = "",
                OperationCode = "RESTORE_PACKAGE"
            }
        };

        var exception = Assert.Throws<ChangeSetValidationException>(() =>
            _planner.Plan(new ChangeSet { Operations = [operation] }));

        Assert.Contains(exception.Errors, error => error.Contains("compensation", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Plan_AcceptsManualNonReversibleOperationWithoutCompensation()
    {
        var plan = _planner.Plan(new ChangeSet
        {
            Operations =
            [
                Operation("manual", compensability: Compensability.NonReversibleManual, omitCompensation: true)
            ]
        });

        Assert.Single(plan.Steps);
        Assert.Null(plan.Steps[0].Compensation);
    }

    [Fact]
    public void ProviderRequestCodec_RejectsCallerIdentityAndUnknownProperties()
    {
        const string payload = """
            {
              "schema_version": "1.0",
              "request_id": "c0c2e0d1-1f12-4e8d-b8df-a3e9a1d49a3f",
              "session_token": "0123456789abcdef0123456789abcdef",
              "nonce": "0123456789abcdef",
              "provider_id": "appearance",
              "op_code": "SET_THEME",
              "resource_scope": { "user": "current" },
              "payload": {},
              "caller_identity": "S-1-5-18"
            }
            """;

        Assert.Throws<JsonException>(() => ProviderRequestCodec.DeserializeStrict(payload));
    }

    [Fact]
    public void ContractJson_UsesSchemaNamesAndStringEnumValues()
    {
        var state = new StateEnvelope
        {
            Kind = "test-state",
            Encoding = "json",
            SchemaVersion = "1.0",
            Sha256 = new string('a', 64),
            Value = JsonSerializer.SerializeToElement(new { enabled = true })
        };
        var journalStep = new JournalStep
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
            BeforeState = state,
            ExpectedState = state,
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
        };

        using var document = JsonDocument.Parse(ContractJson.Serialize(journalStep));
        var root = document.RootElement;

        Assert.Equal("1.0", root.GetProperty("schema_version").GetString());
        Assert.True(root.TryGetProperty("tx_id", out _));
        Assert.Equal("SET_THEME", root.GetProperty("op_code").GetString());
        Assert.Equal("Prepared", root.GetProperty("phase").GetString());
        Assert.Equal("reversible_by_package", root.GetProperty("compensability").GetString());
        Assert.Equal("package_restore", root.GetProperty("compensation_spec").GetProperty("strategy").GetString());
        Assert.Equal("json", root.GetProperty("before_state").GetProperty("encoding").GetString());
    }

    [Fact]
    public void ContractJson_RejectsUnknownNestedWireProperties()
    {
        var state = new StateEnvelope
        {
            Kind = "test-state",
            Encoding = "json",
            SchemaVersion = "1.0",
            Sha256 = new string('a', 64),
            Value = JsonSerializer.SerializeToElement(new { enabled = true })
        };
        var journalStep = new JournalStep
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
            BeforeState = state,
            ExpectedState = state,
            Phase = JournalPhase.Prepared,
            Compensability = Compensability.NonReversibleManual,
            CompensationSpec = null,
            IdempotencyKey = "idempotency-key-123456"
        };

        var json = ContractJson.Serialize(journalStep)
            .Replace("\"encoding\":\"json\"", "\"encoding\":\"json\",\"unexpected\":true", StringComparison.Ordinal);

        Assert.Throws<JsonException>(() => ContractJson.Deserialize<JournalStep>(json));
    }

    private static ChangeOperation Operation(
        string id,
        IReadOnlyList<string>? dependsOn = null,
        IReadOnlyList<string>? conflictsWith = null,
        Compensability compensability = Compensability.ReversibleByPackage,
        bool omitCompensation = false) =>
        new()
        {
            LocalId = id,
            Request = new ProviderOperationRequest
            {
                ProviderId = "test-provider",
                OperationCode = "TEST_OPERATION",
                ResourceScope = $"test/{id}",
                IdempotencyKey = $"key-{id}"
            },
            DependsOn = dependsOn ?? [],
            ConflictsWith = conflictsWith ?? [],
            Compensability = compensability,
            Compensation = omitCompensation ? null : new CompensationSpec
            {
                Strategy = CompensationStrategy.PackageRestore,
                ProviderId = "test-provider",
                OperationCode = "RESTORE_PACKAGE"
            }
        };
}
