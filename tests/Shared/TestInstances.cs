using HoneyDrunk.Flow.Abstractions;
using System.Text.Json;

namespace HoneyDrunk.Flow.Providers.Contract;

/// <summary>Builders for the instances the state contract stores.</summary>
public static class TestInstances
{
    /// <summary>The creation instant every built instance carries.</summary>
    public static readonly DateTimeOffset Created = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Parses a JSON text into an element that owns its document.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The element.</returns>
    public static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>Builds a step record with a fixed execution id.</summary>
    /// <param name="name">The step name.</param>
    /// <param name="output">The output, or null.</param>
    /// <param name="compensated">Whether the record is compensated.</param>
    /// <returns>The record.</returns>
    public static StepRecord Step(string name, JsonElement? output, bool compensated = false) =>
        new(name, "0190a1b2c3d47e5f8a9b0c1d2e3f4a5b", output, Created.AddMinutes(1), compensated ? Created.AddMinutes(2) : null);

    /// <summary>Builds an instance of the <c>order-fulfilment</c> workflow at the given revision.</summary>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="revision">The revision.</param>
    /// <param name="status">The status.</param>
    /// <param name="steps">The completed steps, or none.</param>
    /// <param name="input">The input, or null.</param>
    /// <param name="modifiedAt">When the instance was modified; defaults to a minute after creation.</param>
    /// <param name="workflowName">The workflow name.</param>
    /// <param name="workflowVersion">The workflow version.</param>
    /// <param name="createdAt">The creation instant; defaults to <see cref="Created"/>.</param>
    /// <returns>The instance.</returns>
    public static WorkflowInstance Instance(
        string instanceId = "order:42",
        long revision = 1,
        WorkflowStatus status = WorkflowStatus.Running,
        IReadOnlyList<StepRecord>? steps = null,
        JsonElement? input = null,
        DateTimeOffset? modifiedAt = null,
        string workflowName = "order-fulfilment",
        int workflowVersion = 1,
        DateTimeOffset? createdAt = null)
    {
        var created = createdAt ?? Created;
        var code = status is WorkflowStatus.Running or WorkflowStatus.Completed ? null : "awaiting_payment";
        return new WorkflowInstance(
            instanceId,
            workflowName,
            workflowVersion,
            status,
            (steps ?? []).Count,
            status == WorkflowStatus.Completed ? null : "step" + (steps ?? []).Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            1,
            status == WorkflowStatus.Running,
            code,
            input,
            steps ?? [],
            "corr-1",
            "cause-1",
            created,
            modifiedAt ?? created.AddMinutes(1),
            revision);
    }
}
