using RokHud.Core.Contracts;

namespace RokHud.Core.Coordination;

public sealed record ChangeOperation
{
    public required string LocalId { get; init; }
    public required ProviderOperationRequest Request { get; init; }
    public IReadOnlyList<string> DependsOn { get; init; } = [];
    public IReadOnlyList<string> ConflictsWith { get; init; } = [];
    public required Compensability Compensability { get; init; }
    public CompensationSpec? Compensation { get; init; }
}

public sealed record ChangeSet
{
    public required IReadOnlyList<ChangeOperation> Operations { get; init; }
}

public sealed record PlannedStep
{
    public required string TransactionId { get; init; }
    public required string StepId { get; init; }
    public required string LocalId { get; init; }
    public required ProviderOperationRequest Request { get; init; }
    public required string IdempotencyKey { get; init; }
    public required IReadOnlyList<string> DependsOnStepIds { get; init; }
    public required Compensability Compensability { get; init; }
    public CompensationSpec? Compensation { get; init; }
}

public sealed record TransactionPlan
{
    public required string TransactionId { get; init; }
    public required IReadOnlyList<PlannedStep> Steps { get; init; }
}

public sealed class ChangeSetValidationException(IReadOnlyList<string> errors)
    : Exception(string.Join(" ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

/// <summary>
/// Validates and orders declarative changes. It does not access Windows,
/// providers, the registry, services, files, or journal storage.
/// </summary>
public sealed class ChangeSetPlanner
{
    public TransactionPlan Plan(ChangeSet changeSet)
    {
        ArgumentNullException.ThrowIfNull(changeSet);

        var errors = Validate(changeSet);
        if (errors.Count > 0)
        {
            throw new ChangeSetValidationException(errors);
        }

        var operationsById = changeSet.Operations.ToDictionary(
            operation => operation.LocalId,
            StringComparer.Ordinal);
        var orderedIds = TopologicalOrder(changeSet.Operations, operationsById);
        var transactionId = Guid.NewGuid().ToString("D");
        var stepIds = orderedIds.ToDictionary(
            localId => localId,
            _ => Guid.NewGuid().ToString("D"),
            StringComparer.Ordinal);

        var steps = orderedIds.Select(localId =>
        {
            var operation = operationsById[localId];
            return new PlannedStep
            {
                TransactionId = transactionId,
                StepId = stepIds[localId],
                LocalId = localId,
                Request = operation.Request,
                IdempotencyKey = operation.Request.IdempotencyKey,
                DependsOnStepIds = operation.DependsOn
                    .Select(dependencyId => stepIds[dependencyId])
                    .ToArray(),
                Compensability = operation.Compensability,
                Compensation = operation.Compensation
            };
        }).ToArray();

        return new TransactionPlan
        {
            TransactionId = transactionId,
            Steps = steps
        };
    }

    private static List<string> Validate(ChangeSet changeSet)
    {
        var errors = new List<string>();
        if (changeSet.Operations is null || changeSet.Operations.Count == 0)
        {
            errors.Add("A ChangeSet must contain at least one operation.");
            return errors;
        }

        var byId = new Dictionary<string, ChangeOperation>(StringComparer.Ordinal);
        var idempotencyKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var operation in changeSet.Operations)
        {
            if (operation is null)
            {
                errors.Add("ChangeSet cannot contain a null operation.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(operation.LocalId))
            {
                errors.Add("Every operation requires a non-empty local ID.");
                continue;
            }

            if (!byId.TryAdd(operation.LocalId, operation))
            {
                errors.Add($"Duplicate operation ID '{operation.LocalId}'.");
                continue;
            }

            if (!Enum.IsDefined(operation.Compensability))
            {
                errors.Add($"Operation '{operation.LocalId}' has an unknown compensability value.");
            }

            if (operation.DependsOn is null || operation.ConflictsWith is null)
            {
                errors.Add($"Operation '{operation.LocalId}' has a null dependency or conflict list.");
                continue;
            }

            if (operation.Request is null)
            {
                errors.Add($"Operation '{operation.LocalId}' requires a provider request.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(operation.Request.ProviderId) ||
                string.IsNullOrWhiteSpace(operation.Request.OperationCode) ||
                string.IsNullOrWhiteSpace(operation.Request.ResourceScope) ||
                string.IsNullOrWhiteSpace(operation.Request.IdempotencyKey) ||
                operation.Request.Parameters is null)
            {
                errors.Add($"Operation '{operation.LocalId}' has an incomplete provider request or null parameters.");
            }

            if (!string.IsNullOrWhiteSpace(operation.Request.IdempotencyKey) &&
                !idempotencyKeys.Add(operation.Request.IdempotencyKey))
            {
                errors.Add($"Duplicate idempotency key '{operation.Request.IdempotencyKey}'.");
            }

            if (operation.Compensability == Compensability.NonReversibleManual)
            {
                if (operation.Compensation is not null)
                {
                    errors.Add($"Non-reversible operation '{operation.LocalId}' must not define compensation.");
                }
            }
            else if (!IsValidCompensation(operation.Compensation))
            {
                errors.Add($"Reversible operation '{operation.LocalId}' requires a complete compensation specification.");
            }
        }

        foreach (var operation in byId.Values)
        {
            // Invalid collections were already reported above. Do not dereference them again.
            if (operation.DependsOn is null || operation.ConflictsWith is null)
            {
                continue;
            }

            var seenDependencies = new HashSet<string>(StringComparer.Ordinal);
            foreach (var dependency in operation.DependsOn)
            {
                if (string.IsNullOrWhiteSpace(dependency))
                {
                    errors.Add($"Operation '{operation.LocalId}' has an empty dependency ID.");
                }
                else if (!seenDependencies.Add(dependency))
                {
                    errors.Add($"Operation '{operation.LocalId}' repeats dependency '{dependency}'.");
                }
                else if (!byId.ContainsKey(dependency))
                {
                    errors.Add($"Operation '{operation.LocalId}' depends on unknown operation '{dependency}'.");
                }
                else if (StringComparer.Ordinal.Equals(operation.LocalId, dependency))
                {
                    errors.Add($"Operation '{operation.LocalId}' cannot depend on itself.");
                }
            }

            var seenConflicts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var conflict in operation.ConflictsWith)
            {
                if (string.IsNullOrWhiteSpace(conflict))
                {
                    errors.Add($"Operation '{operation.LocalId}' has an empty conflict ID.");
                }
                else if (!seenConflicts.Add(conflict))
                {
                    errors.Add($"Operation '{operation.LocalId}' repeats conflict '{conflict}'.");
                }
                else if (!byId.ContainsKey(conflict))
                {
                    errors.Add($"Operation '{operation.LocalId}' conflicts with unknown operation '{conflict}'.");
                }
                else if (StringComparer.Ordinal.Equals(operation.LocalId, conflict))
                {
                    errors.Add($"Operation '{operation.LocalId}' cannot conflict with itself.");
                }
                else
                {
                    errors.Add($"Operations '{operation.LocalId}' and '{conflict}' are mutually conflicting.");
                }
            }
        }

        if (errors.Count == 0 && HasCycle(byId))
        {
            errors.Add("ChangeSet dependency graph contains a cycle.");
        }

        return errors;
    }

    private static bool IsValidCompensation(CompensationSpec? compensation) =>
        compensation is not null &&
        Enum.IsDefined(compensation.Strategy) &&
        !string.IsNullOrWhiteSpace(compensation.ProviderId) &&
        !string.IsNullOrWhiteSpace(compensation.OperationCode) &&
        compensation.Parameters is not null;

    private static bool HasCycle(IReadOnlyDictionary<string, ChangeOperation> operations)
    {
        try
        {
            _ = TopologicalOrder(operations.Values.ToArray(), operations);
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static IReadOnlyList<string> TopologicalOrder(
        IReadOnlyList<ChangeOperation> operations,
        IReadOnlyDictionary<string, ChangeOperation> operationsById)
    {
        var indegree = operations.ToDictionary(
            operation => operation.LocalId,
            operation => operation.DependsOn.Count,
            StringComparer.Ordinal);
        var dependents = operations.ToDictionary(
            operation => operation.LocalId,
            _ => new List<string>(),
            StringComparer.Ordinal);

        foreach (var operation in operations)
        {
            foreach (var dependency in operation.DependsOn)
            {
                dependents[dependency].Add(operation.LocalId);
            }
        }

        var ready = new SortedSet<string>(
            indegree.Where(pair => pair.Value == 0).Select(pair => pair.Key),
            StringComparer.Ordinal);
        var ordered = new List<string>(operations.Count);

        while (ready.Count > 0)
        {
            var current = ready.Min!;
            ready.Remove(current);
            ordered.Add(current);

            foreach (var dependent in dependents[current])
            {
                indegree[dependent]--;
                if (indegree[dependent] == 0)
                {
                    ready.Add(dependent);
                }
            }
        }

        if (ordered.Count != operationsById.Count)
        {
            throw new InvalidOperationException("Dependency cycle detected.");
        }

        return ordered;
    }
}
