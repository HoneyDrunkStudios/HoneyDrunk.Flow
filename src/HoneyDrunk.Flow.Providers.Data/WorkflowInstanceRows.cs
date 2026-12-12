using HoneyDrunk.Flow.Abstractions;
using System.Text.Json;

namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>Converts between an instance and its row, with the explicit status words and the steps encoding.</summary>
internal static class WorkflowInstanceRows
{
    /// <summary>Makes the row for an instance.</summary>
    /// <param name="instance">The instance, already checked by the shared rules.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentException">The completed steps do not fit the column.</exception>
    internal static WorkflowInstanceEntity ToRow(WorkflowInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return new WorkflowInstanceEntity
        {
            Id = instance.InstanceId,
            WorkflowName = instance.WorkflowName,
            WorkflowVersion = instance.WorkflowVersion,
            Status = WorkflowStatusCodes.ToCode(instance.Status),
            CurrentStep = instance.CurrentStep,
            CurrentStepName = instance.CurrentStepName,
            Attempt = instance.Attempt,
            IsStepInFlight = instance.IsStepInFlight,
            Code = instance.Code,
            InputJson = instance.Input?.GetRawText(),
            StepsJson = StepsJson.Write(instance.Steps),
            CorrelationId = instance.CorrelationId,
            CausationId = instance.CausationId,
            CreatedAt = instance.CreatedAt.ToUniversalTime(),
            ModifiedAt = instance.ModifiedAt.ToUniversalTime(),
            Revision = instance.Revision,
        };
    }

    /// <summary>Makes the instance a row stands for.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The instance.</returns>
    /// <exception cref="InvalidOperationException">A stored column does not hold what the contract allows; the message names the column, never its content.</exception>
    internal static WorkflowInstance ToInstance(WorkflowInstanceEntity row)
    {
        try
        {
            return new WorkflowInstance(
                row.Id,
                row.WorkflowName,
                row.WorkflowVersion,
                WorkflowStatusCodes.FromCode(row.Status),
                row.CurrentStep,
                row.CurrentStepName,
                row.Attempt,
                row.IsStepInFlight,
                row.Code,
                ReadInput(row.InputJson),
                StepsJson.Read(row.StepsJson),
                row.CorrelationId,
                row.CausationId,
                row.CreatedAt.ToUniversalTime(),
                row.ModifiedAt.ToUniversalTime(),
                row.Revision);
        }
        catch (ArgumentException)
        {
            // A record refused a stored value; its message names a parameter, never the value, but the row's own
            // text is not trusted to stay out of it, so only the rule is reported.
            throw new InvalidOperationException("A stored workflow instance holds a value the workflow contract does not allow.");
        }
    }

    private static JsonElement? ReadInput(string? inputJson)
    {
        if (inputJson is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(inputJson, StepsJson.ParseOptions);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? document.RootElement.Clone()
                : throw new InvalidOperationException("The stored InputJson column of a workflow instance is not a JSON object.");
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("The stored InputJson column of a workflow instance is not valid JSON.");
        }
    }
}
