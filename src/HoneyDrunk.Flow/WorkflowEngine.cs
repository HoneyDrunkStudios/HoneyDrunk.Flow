using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.Logging;

namespace HoneyDrunk.Flow;

/// <summary>
/// The in-process engine (ADR-0024 D14). It runs a definition's steps in order, saves the instance before and
/// after every step, rests when a step asks to wait and resumes on a host's signal. A host makes one engine call
/// per instance at a time; a second call loses the compare-and-set and throws
/// <see cref="WorkflowConflictException"/> (ADR-0024 D13).
/// </summary>
internal sealed class WorkflowEngine : IWorkflowEngine
{
    private readonly IWorkflowState state;
    private readonly TimeProvider time;
    private readonly ITelemetryActivityFactory activities;
    private readonly ILogger<WorkflowEngine> logger;
    private readonly CompensationWalk walk;
    private readonly StepRunner runner;

    /// <summary>Initializes a new instance of the <see cref="WorkflowEngine"/> class.</summary>
    /// <param name="state">The durable state of the instances.</param>
    /// <param name="time">The clock every timestamp and execution id comes from.</param>
    /// <param name="activities">The telemetry activity factory.</param>
    /// <param name="logger">The logger.</param>
    public WorkflowEngine(IWorkflowState state, TimeProvider time, ITelemetryActivityFactory activities, ILogger<WorkflowEngine> logger)
    {
        this.state = state ?? throw new ArgumentNullException(nameof(state));
        this.time = time ?? throw new ArgumentNullException(nameof(time));
        this.activities = activities ?? throw new ArgumentNullException(nameof(activities));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.walk = new CompensationWalk(state, time);
        this.runner = new StepRunner(state, time, this.walk);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> StartAsync(IWorkflow workflow, WorkflowStart start, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(start);
        using var activity = FlowTelemetry.StartWorkflow(this.activities, FlowTelemetry.StartOperation);
        DefinitionCheck.Validate(workflow);

        var existing = await this.state.FindAsync(start.InstanceId, cancellationToken);
        WorkflowInstance result;
        if (existing is not null)
        {
            DefinitionCheck.AgainstInstance(workflow, existing);
            result = existing;
        }
        else
        {
            var now = this.time.GetUtcNow();
            var created = new WorkflowInstance(
                start.InstanceId,
                workflow.Name,
                workflow.Version,
                WorkflowStatus.Running,
                0,
                workflow.Steps[0].Name,
                0,
                false,
                null,
                start.Input,
                [],
                start.CorrelationId,
                start.CausationId,
                now,
                now,
                1);
            result = await this.state.TryCreateAsync(created, cancellationToken)
                ? await this.runner.RunAsync(workflow, created, null, false, cancellationToken)
                : await this.FindWinnerAsync(workflow, start.InstanceId, cancellationToken);
        }

        FlowLog.Operation(this.logger, FlowTelemetry.StartOperation, result.InstanceId, result.Status);
        return InstanceSnapshots.From(result);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> ResumeAsync(IWorkflow workflow, string instanceId, WorkflowSignal signal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        ArgumentNullException.ThrowIfNull(signal);
        using var activity = FlowTelemetry.StartWorkflow(this.activities, FlowTelemetry.ResumeOperation);
        DefinitionCheck.Validate(workflow);

        var stored = await this.FindExistingAsync(instanceId, cancellationToken);
        DefinitionCheck.AgainstInstance(workflow, stored);

        var result = stored.Status switch
        {
            WorkflowStatus.Failing or WorkflowStatus.Cancelling =>
                throw Refused(FlowRefusals.NotResumable, "The workflow instance '" + instanceId + "' is " + stored.Status.ToString().ToLowerInvariant() + " and cannot be resumed"),
            WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled => stored,
            WorkflowStatus.Running or WorkflowStatus.Waiting or WorkflowStatus.Paused =>
                await this.runner.RunAsync(workflow, stored, signal, stored.IsStepInFlight, cancellationToken),
            _ => throw new InvalidOperationException("The stored instance has a status this engine does not know."),
        };

        FlowLog.Operation(this.logger, FlowTelemetry.ResumeOperation, result.InstanceId, result.Status);
        return InstanceSnapshots.From(result);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> PauseAsync(string instanceId, string reasonCode, CancellationToken cancellationToken = default)
    {
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        ArgumentChecks.ReasonCode(reasonCode, nameof(reasonCode));
        using var activity = FlowTelemetry.StartWorkflow(this.activities, FlowTelemetry.PauseOperation);

        var stored = await this.FindExistingAsync(instanceId, cancellationToken);
        var result = stored.Status switch
        {
            WorkflowStatus.Failing or WorkflowStatus.Cancelling =>
                throw Refused(FlowRefusals.NotPausable, "The workflow instance '" + instanceId + "' is " + stored.Status.ToString().ToLowerInvariant() + " and cannot be paused"),
            WorkflowStatus.Running or WorkflowStatus.Waiting =>
                await InstanceSave.SaveAsync(this.state, this.time, stored, stored with { Status = WorkflowStatus.Paused, Code = reasonCode }, cancellationToken),
            WorkflowStatus.Paused or WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled => stored,
            _ => throw new InvalidOperationException("The stored instance has a status this engine does not know."),
        };

        FlowLog.Operation(this.logger, FlowTelemetry.PauseOperation, result.InstanceId, result.Status);
        return InstanceSnapshots.From(result);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> CancelAsync(IWorkflow workflow, string instanceId, string reasonCode, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        ArgumentChecks.ReasonCode(reasonCode, nameof(reasonCode));
        using var activity = FlowTelemetry.StartWorkflow(this.activities, FlowTelemetry.CancelOperation);
        DefinitionCheck.Validate(workflow);

        var stored = await this.FindExistingAsync(instanceId, cancellationToken);
        DefinitionCheck.AgainstInstance(workflow, stored);

        var result = stored.Status switch
        {
            WorkflowStatus.Failing =>
                throw Refused(FlowRefusals.NotResumable, "The workflow instance '" + instanceId + "' is failing and cannot be cancelled"),
            WorkflowStatus.Running or WorkflowStatus.Waiting or WorkflowStatus.Paused =>
                await this.walk.RunAsync(
                    workflow,
                    await InstanceSave.SaveAsync(this.state, this.time, stored, stored with { Status = WorkflowStatus.Cancelling, Code = reasonCode, IsStepInFlight = false }, cancellationToken),
                    WorkflowStatus.Cancelled,
                    cancellationToken),
            WorkflowStatus.Cancelling or WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled => stored,
            _ => throw new InvalidOperationException("The stored instance has a status this engine does not know."),
        };

        FlowLog.Operation(this.logger, FlowTelemetry.CancelOperation, result.InstanceId, result.Status);
        return InstanceSnapshots.From(result);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> CompensateAsync(IWorkflow workflow, string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        using var activity = FlowTelemetry.StartWorkflow(this.activities, FlowTelemetry.CompensateOperation);
        DefinitionCheck.Validate(workflow);

        var stored = await this.FindExistingAsync(instanceId, cancellationToken);
        DefinitionCheck.AgainstInstance(workflow, stored);

        var result = stored.Status switch
        {
            WorkflowStatus.Failing => await this.walk.RunAsync(workflow, stored, WorkflowStatus.Failed, cancellationToken),
            WorkflowStatus.Cancelling => await this.walk.RunAsync(workflow, stored, WorkflowStatus.Cancelled, cancellationToken),
            WorkflowStatus.Running or WorkflowStatus.Waiting or WorkflowStatus.Paused or WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled => stored,
            _ => throw new InvalidOperationException("The stored instance has a status this engine does not know."),
        };

        FlowLog.Operation(this.logger, FlowTelemetry.CompensateOperation, result.InstanceId, result.Status);
        return InstanceSnapshots.From(result);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot?> GetStatusAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        using var activity = FlowTelemetry.StartWorkflow(this.activities, FlowTelemetry.StatusOperation);

        var stored = await this.state.FindAsync(instanceId, cancellationToken);
        if (stored is null)
        {
            FlowLog.NotFound(this.logger, FlowTelemetry.StatusOperation, instanceId);
            return null;
        }

        FlowLog.Operation(this.logger, FlowTelemetry.StatusOperation, stored.InstanceId, stored.Status);
        return InstanceSnapshots.From(stored);
    }

    private static WorkflowRefusedException Refused(string code, string rule) => new(code, rule + " (" + code + ").");

    private async Task<WorkflowInstance> FindExistingAsync(string instanceId, CancellationToken cancellationToken) =>
        await this.state.FindAsync(instanceId, cancellationToken)
            ?? throw Refused(FlowRefusals.UnknownInstance, "The workflow instance '" + instanceId + "' does not exist");

    /// <summary>Answers a start whose create lost: the instance the other caller made is the answer.</summary>
    private async Task<WorkflowInstance> FindWinnerAsync(IWorkflow workflow, string instanceId, CancellationToken cancellationToken)
    {
        var winner = await this.state.FindAsync(instanceId, cancellationToken) ?? throw new WorkflowConflictException(instanceId);
        DefinitionCheck.AgainstInstance(workflow, winner);
        return winner;
    }
}
