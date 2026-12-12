using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using System.Diagnostics;

namespace HoneyDrunk.Flow;

/// <summary>
/// Activity names, the tag allowlist and the outcome words. Only metadata crosses the telemetry boundary: names, ids,
/// codes, counts, statuses and outcomes, never an input, an output, a signal payload or an exception message
/// (ADR-0024 D10). Every tag name the engine sets is a constant here.
/// </summary>
internal static class FlowTelemetry
{
    /// <summary>Activity for one engine call.</summary>
    public const string WorkflowActivity = "flow.workflow";

    /// <summary>Activity for one execution of a step.</summary>
    public const string StepActivity = "flow.step";

    /// <summary>Activity for one compensation call.</summary>
    public const string CompensationActivity = "flow.compensation";

    /// <summary>Activity for one state-provider call.</summary>
    public const string StateActivity = "flow.state";

    /// <summary>The operation tag.</summary>
    public const string Operation = "flow.operation";

    /// <summary>The workflow name tag.</summary>
    public const string WorkflowName = "flow.workflow_name";

    /// <summary>The workflow version tag.</summary>
    public const string WorkflowVersion = "flow.workflow_version";

    /// <summary>The instance id tag.</summary>
    public const string InstanceId = "flow.instance_id";

    /// <summary>The step name tag.</summary>
    public const string StepName = "flow.step_name";

    /// <summary>The attempt tag: the stored attempt number of one execution.</summary>
    public const string Attempt = "flow.attempt";

    /// <summary>The status tag.</summary>
    public const string Status = "flow.status";

    /// <summary>The code tag: a waiting, pause, cancel or failure code.</summary>
    public const string Code = "flow.code";

    /// <summary>The provider tag: the wrapped state provider's type name.</summary>
    public const string Provider = "flow.provider";

    /// <summary>The outcome tag.</summary>
    public const string Outcome = "flow.outcome";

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

    /// <summary>The state provider's find operation.</summary>
    public const string FindOperation = "find";

    /// <summary>The state provider's create operation.</summary>
    public const string CreateOperation = "create";

    /// <summary>The state provider's save operation.</summary>
    public const string SaveOperation = "save";

    /// <summary>The state provider's delete operation.</summary>
    public const string DeleteOperation = "delete";

    /// <summary>The call returned.</summary>
    public const string Success = "success";

    /// <summary>The call threw, or a step ended failed.</summary>
    public const string Error = "error";

    /// <summary>The caller's cancellation ended the call.</summary>
    public const string Cancelled = "cancelled";

    /// <summary>Starts the activity of one engine call, carrying its operation and the instance id.</summary>
    /// <param name="telemetry">The activity factory.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="instanceId">The instance id.</param>
    /// <returns>The activity, or <see langword="null"/> when not sampled.</returns>
    public static Activity? StartWorkflow(ITelemetryActivityFactory telemetry, string operation, string instanceId) =>
        Start(telemetry, WorkflowActivity, Tags(operation, instanceId));

    /// <summary>Starts the activity of one execution of a step.</summary>
    /// <param name="telemetry">The activity factory.</param>
    /// <param name="context">The context the step runs with.</param>
    /// <param name="workflowVersion">The version of the definition.</param>
    /// <returns>The activity, or <see langword="null"/> when not sampled.</returns>
    public static Activity? StartStep(ITelemetryActivityFactory telemetry, StepContext context, int workflowVersion)
    {
        var tags = Tags(null, context.InstanceId);
        tags[WorkflowName] = context.WorkflowName;
        tags[WorkflowVersion] = workflowVersion;
        tags[StepName] = context.StepName;
        tags[Attempt] = context.Attempt;
        return Start(telemetry, StepActivity, tags);
    }

    /// <summary>Starts the activity of one compensation call.</summary>
    /// <param name="telemetry">The activity factory.</param>
    /// <param name="context">The context the compensation runs with.</param>
    /// <param name="workflowVersion">The version of the definition.</param>
    /// <returns>The activity, or <see langword="null"/> when not sampled.</returns>
    public static Activity? StartCompensation(ITelemetryActivityFactory telemetry, CompensationContext context, int workflowVersion)
    {
        var tags = Tags(null, context.InstanceId);
        tags[WorkflowName] = context.WorkflowName;
        tags[WorkflowVersion] = workflowVersion;
        tags[StepName] = context.StepName;
        return Start(telemetry, CompensationActivity, tags);
    }

    /// <summary>Starts the activity of one state-provider call.</summary>
    /// <param name="telemetry">The activity factory.</param>
    /// <param name="operation">The state operation.</param>
    /// <param name="instanceId">The instance id; left off the activity when it is not a well-formed id.</param>
    /// <param name="provider">The provider's type name.</param>
    /// <returns>The activity, or <see langword="null"/> when not sampled.</returns>
    public static Activity? StartState(ITelemetryActivityFactory telemetry, string operation, string instanceId, string provider)
    {
        var tags = Tags(operation, instanceId);
        tags[Provider] = provider;
        return Start(telemetry, StateActivity, tags);
    }

    /// <summary>Tags an engine call's activity with the definition it runs.</summary>
    /// <param name="activity">The activity.</param>
    /// <param name="workflow">The definition, already checked against the limits.</param>
    public static void NameWorkflow(Activity? activity, IWorkflow workflow)
    {
        activity?.SetTag(WorkflowName, workflow.Name);
        activity?.SetTag(WorkflowVersion, workflow.Version);
    }

    /// <summary>Ends an engine call's activity with the instance it answered, and a success outcome.</summary>
    /// <param name="activity">The activity.</param>
    /// <param name="instance">The instance the call answered, or null when none was found.</param>
    public static void EndWorkflow(Activity? activity, WorkflowInstance? instance)
    {
        if (instance is not null)
        {
            activity?.SetTag(WorkflowName, instance.WorkflowName);
            activity?.SetTag(WorkflowVersion, instance.WorkflowVersion);
            activity?.SetTag(Status, StatusName(instance.Status));
            activity?.SetTag(Code, instance.Code);
        }

        activity?.SetTag(Outcome, Success);
    }

    /// <summary>The lower-case name of a status, as the stored table spells it.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The name.</returns>
    public static string StatusName(WorkflowStatus status) => status.ToString().ToLowerInvariant();

    /// <summary>Tells whether an exception is the caller's own cancellation rather than a failure inside the call.</summary>
    /// <param name="error">The exception.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>Whether the caller cancelled.</returns>
    public static bool IsCallerCancellation(Exception error, CancellationToken cancellationToken) =>
        error is OperationCanceledException && cancellationToken.IsCancellationRequested;

    private static Dictionary<string, object?> Tags(string? operation, string instanceId)
    {
        var tags = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (operation is not null)
        {
            tags[Operation] = operation;
        }

        if (ArgumentChecks.IsInstanceId(instanceId))
        {
            tags[InstanceId] = instanceId;
        }

        return tags;
    }

    private static Activity? Start(ITelemetryActivityFactory telemetry, string name, Dictionary<string, object?> tags) =>
        telemetry.Start(name, tags);
}
