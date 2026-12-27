using System.Text.Json;
using RokHud.Core.Contracts;
using RokHud.Core.Coordination;
using Xunit;

namespace RokHud.Core.Tests;

public sealed class ChangeSetPlannerTests
{
    private readonly ChangeSetPlanner _planner = new();

    [Fact]
    public void Plan_OrdersDependencies_AndBindsTransactionAndStepIds()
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
        Assert.All(plan.Steps, step => Assert.False(string.IsNullOrWhiteSpace(step.StepId)));
        Assert.All(plan.Steps, step => Assert.Equal(step.Request.IdempotencyKey, step.IdempotencyKey));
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
    public void Plan_RejectsConflictingOperations()
    {
        var changeSet = new ChangeSet
        {
            Operations =
            [
                Operation("appearance", conflictsWith: ["power"]),
                Operation("power")
            ]
        };

        var exception = Assert.Throws<ChangeSetValidationException>(() => _planner.Plan(changeSet));

        Assert.Contains(exception.Errors, error => error.Contains("conflicting", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Plan_RejectsReversibleOperationWithoutCompensation()
    {
        var changeSet = new ChangeSet
        {
            Operations =
            [
                Operation("reversible", omitCompensation: true)
            ]
        };

        var exception = Assert.Throws<ChangeSetValidationException>(() => _planner.Plan(changeSet));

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
    public void StrictProviderRequestCodec_RejectsCallerIdentityPayload()
    {
        const string payload = """
            {
              "providerId": "appearance",
              "operationCode": "set-theme",
              "resourceScope": "user/theme",
              "idempotencyKey": "request-1",
              "caller_identity": "S-1-5-18"
            }
            """;

        Assert.Throws<JsonException>(() => ProviderRequestCodec.DeserializeStrict(payload));
    }

    [Fact]
    public void ProviderRequest_HasNoCallerIdentityProperty()
    {
        Assert.Null(typeof(ProviderRequest).GetProperty("CallerIdentity"));
        Assert.Null(typeof(ProviderRequest).GetProperty("caller_identity"));
    }

    private static ChangeOperation Operation(
        string id,
        IReadOnlyList<string>? dependsOn = null,
        IReadOnlyList<string>? conflictsWith = null,
        Compensability compensability = Compensability.ReversibleByPackage,
        CompensationSpec? compensation = null,
        bool omitCompensation = false) =>
        new()
        {
            LocalId = id,
            Request = new ProviderRequest
            {
                ProviderId = "test-provider",
                OperationCode = "test-operation",
                ResourceScope = $"test/{id}",
                IdempotencyKey = $"key-{id}"
            },
            DependsOn = dependsOn ?? [],
            ConflictsWith = conflictsWith ?? [],
            Compensability = compensability,
            Compensation = omitCompensation ? null : compensation ?? new CompensationSpec
            {
                Strategy = CompensationStrategy.PackageRestore,
                ProviderId = "test-provider",
                OperationCode = "restore-package"
            }
        };
}
