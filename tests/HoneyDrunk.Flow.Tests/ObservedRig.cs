using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.InMemory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace HoneyDrunk.Flow.Tests;

/// <summary>
/// An engine over an observing state wrapper, a fake clock, a telemetry factory that keeps every activity and a
/// logger that keeps every entry at every level.
/// </summary>
internal sealed class ObservedRig : IDisposable
{
    /// <summary>The names of the ten tags the engine may set, and no others.</summary>
    public static readonly string[] TagNames =
    [
        "flow.operation", "flow.workflow_name", "flow.workflow_version", "flow.instance_id", "flow.step_name",
        "flow.attempt", "flow.status", "flow.code", "flow.provider", "flow.outcome",
    ];

    /// <summary>Initializes a new instance of the <see cref="ObservedRig"/> class.</summary>
    /// <param name="inner">The state the wrapper observes; the rig's in-memory state when null.</param>
    public ObservedRig(IWorkflowState? inner = null)
    {
        var observed = new ObservedWorkflowState(inner ?? this.State, (inner ?? this.State).GetType().Name, this.Telemetry);
        this.Engine = new WorkflowEngine(observed, this.Time, this.Telemetry, new Logger<WorkflowEngine>(this.Logs));
    }

    /// <summary>Gets the fake clock.</summary>
    public FakeTimeProvider Time { get; } = new(EngineRig.Start);

    /// <summary>Gets the in-memory state.</summary>
    public InMemoryWorkflowState State { get; } = new();

    /// <summary>Gets the telemetry factory that keeps every activity.</summary>
    public RecordingTelemetryActivityFactory Telemetry { get; } = new();

    /// <summary>Gets the logger that keeps every entry.</summary>
    public ListLogger Logs { get; } = new();

    /// <summary>Gets the engine.</summary>
    public WorkflowEngine Engine { get; }

    /// <summary>Gets the tag value of an activity as a string.</summary>
    /// <param name="activity">The activity.</param>
    /// <param name="tag">The tag name.</param>
    /// <returns>The value, or null when the tag is not set.</returns>
    public static string? Tag(System.Diagnostics.Activity activity, string tag) =>
        activity.GetTagItem(tag) is { } value ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) : null;

    /// <inheritdoc />
    public void Dispose() => this.Logs.Dispose();
}
