using HoneyDrunk.Kernel.Abstractions.Telemetry;
using System.Diagnostics;

namespace HoneyDrunk.Flow;

/// <summary>
/// Activity names and the tag allowlist. Only metadata crosses the telemetry boundary: names, ids, codes, counts
/// and outcomes, never an input, an output or a signal payload (ADR-0024 D10).
/// </summary>
internal static class FlowTelemetry
{
    /// <summary>Activity for one engine call.</summary>
    public const string WorkflowActivity = "flow.workflow";

    /// <summary>The operation tag.</summary>
    public const string Operation = "flow.operation";

    /// <summary>The start operation.</summary>
    public const string StartOperation = "start";

    /// <summary>The resume operation.</summary>
    public const string ResumeOperation = "resume";

    /// <summary>The pause operation.</summary>
    public const string PauseOperation = "pause";

    /// <summary>The cancel operation.</summary>
    public const string CancelOperation = "cancel";

    /// <summary>The compensate operation.</summary>
    public const string CompensateOperation = "compensate";

    /// <summary>The status operation.</summary>
    public const string StatusOperation = "status";

    /// <summary>Starts the activity of one engine call, carrying its operation.</summary>
    /// <param name="telemetry">The activity factory.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>The activity, or <see langword="null"/> when not sampled.</returns>
    public static Activity? StartWorkflow(ITelemetryActivityFactory telemetry, string operation) =>
        telemetry.Start(WorkflowActivity, new Dictionary<string, object?>(StringComparer.Ordinal) { [Operation] = operation });
}
