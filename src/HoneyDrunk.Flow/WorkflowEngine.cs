using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace HoneyDrunk.Flow;

/// <summary>
/// The in-process engine (ADR-0024 D14). It runs a definition's steps in order, saves the instance before and
/// after every step, rests when a step asks to wait and resumes on a host's signal. A host makes one engine call
/// per instance at a time, pause and cancel included. The engine cannot tell a dead call from a live one, so a resume,
/// pause or cancel on a running instance takes it over; the call that saved last wins and the other throws
/// <see cref="WorkflowConflictException"/> at its next save, after its step may have run (ADR-0024 D13).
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
        this.walk = new CompensationWalk(state, time, activities, logger);
        this.runner = new StepRunner(state, time, this.walk, activities, logger);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> StartAsync(IWorkflow workflow, WorkflowStart start, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(start);
        return await this.AnswerAsync(FlowTelemetry.StartOperation, start.InstanceId, workflow, () => this.StartCoreAsync(workflow, start, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> ResumeAsync(IWorkflow workflow, string instanceId, WorkflowSignal signal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        ArgumentNullException.ThrowIfNull(signal);
        return await this.AnswerAsync(FlowTelemetry.ResumeOperation, instanceId, workflow, () => this.ResumeCoreAsync(workflow, instanceId, signal, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> PauseAsync(string instanceId, string reasonCode, CancellationToken cancellationToken = default)
    {
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        ArgumentChecks.ReasonCode(reasonCode, nameof(reasonCode));
        return await this.AnswerAsync(FlowTelemetry.PauseOperation, instanceId, null, () => this.PauseCoreAsync(instanceId, reasonCode, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> CancelAsync(IWorkflow workflow, string instanceId, string reasonCode, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        ArgumentChecks.ReasonCode(reasonCode, nameof(reasonCode));
        return await this.AnswerAsync(FlowTelemetry.CancelOperation, instanceId, workflow, () => this.CancelCoreAsync(workflow, instanceId, reasonCode, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot> CompensateAsync(IWorkflow workflow, string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        return await this.AnswerAsync(FlowTelemetry.CompensateOperation, instanceId, workflow, () => this.CompensateCoreAsync(workflow, instanceId, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<WorkflowSnapshot?> GetStatusAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentChecks.InstanceId(instanceId, nameof(instanceId));
        var stored = await this.CallAsync(FlowTelemetry.StatusOperation, instanceId, null, () => this.state.FindAsync(instanceId, cancellationToken), cancellationToken);
        return stored is null ? null : InstanceSnapshots.From(stored);
    }

    private static WorkflowRefusedException Refused(string code, string rule) => new(code, rule + " (" + code + ").");

    private static void End(Activity? activity, string outcome) => activity?.SetTag(FlowTelemetry.Outcome, outcome);

    private async Task<WorkflowSnapshot> AnswerAsync(string operation, string instanceId, IWorkflow? workflow, Func<Task<WorkflowInstance?>> body, CancellationToken cancellationToken) =>
        InstanceSnapshots.From(await this.CallAsync(operation, instanceId, workflow, body, cancellationToken)
            ?? throw new InvalidOperationException("An engine call that runs a definition answers an instance."));

    /// <summary>
    /// Runs one engine call in its activity and closes it on every exit path: the definition is checked first, the
    /// activity gets its status, code and a success outcome, and a refusal, a conflict or any other exception is
    /// tagged <c>error</c>, logged by its type name and rethrown, while the caller's cancellation is tagged
    /// <c>cancelled</c>. One debug line says how the call ended.
    /// </summary>
    private async Task<WorkflowInstance?> CallAsync(string operation, string instanceId, IWorkflow? workflow, Func<Task<WorkflowInstance?>> body, CancellationToken cancellationToken)
    {
        using var activity = FlowTelemetry.StartWorkflow(this.activities, operation, instanceId);
        try
        {
            if (workflow is not null)
            {
                DefinitionCheck.Validate(workflow);
                FlowTelemetry.NameWorkflow(activity, workflow);
            }

            var result = await body();
            FlowTelemetry.EndWorkflow(activity, result);
            if (result is null)
            {
                FlowLog.NotFound(this.logger, operation, instanceId, FlowTelemetry.Success);
            }
            else
            {
                FlowLog.Operation(this.logger, operation, result.InstanceId, result.WorkflowName, result.WorkflowVersion, result.Status, result.Code, FlowTelemetry.Success);
            }

            return result;
        }
        catch (Exception error) when (!FlowTelemetry.IsCallerCancellation(error, cancellationToken))
        {
            End(activity, FlowTelemetry.Error);
            FlowLog.OperationFailed(this.logger, operation, instanceId, FlowTelemetry.Error, error.GetType().Name);
            throw;
        }
        catch (OperationCanceledException error)
        {
            End(activity, FlowTelemetry.Cancelled);
            FlowLog.OperationFailed(this.logger, operation, instanceId, FlowTelemetry.Cancelled, error.GetType().Name);
            throw;
        }
    }

    private async Task<WorkflowInstance?> StartCoreAsync(IWorkflow workflow, WorkflowStart start, CancellationToken cancellationToken)
    {
        var existing = await this.state.FindAsync(start.InstanceId, cancellationToken);
        if (existing is not null)
        {
            DefinitionCheck.AgainstInstance(workflow, existing);
            return existing;
        }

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
        return await this.state.TryCreateAsync(created, cancellationToken)
            ? await this.runner.RunAsync(workflow, created, null, false, cancellationToken)
            : await this.FindWinnerAsync(workflow, start.InstanceId, cancellationToken);
    }

    private async Task<WorkflowInstance?> ResumeCoreAsync(IWorkflow workflow, string instanceId, WorkflowSignal signal, CancellationToken cancellationToken)
    {
        var stored = await this.FindExistingAsync(instanceId, cancellationToken);
        DefinitionCheck.AgainstInstance(workflow, stored);

        return stored.Status switch
        {
            WorkflowStatus.Failing or WorkflowStatus.Cancelling =>
                throw Refused(FlowRefusals.NotResumable, "The workflow instance '" + instanceId + "' is " + FlowTelemetry.StatusName(stored.Status) + " and cannot be resumed"),
            WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled => stored,
            WorkflowStatus.Running or WorkflowStatus.Waiting or WorkflowStatus.Paused =>
                await this.runner.RunAsync(workflow, stored, signal, stored.IsStepInFlight, cancellationToken),
            _ => throw new InvalidOperationException("The stored instance has a status this engine does not know."),
        };
    }

    private async Task<WorkflowInstance?> PauseCoreAsync(string instanceId, string reasonCode, CancellationToken cancellationToken)
    {
        var stored = await this.FindExistingAsync(instanceId, cancellationToken);
        return stored.Status switch
        {
            WorkflowStatus.Failing or WorkflowStatus.Cancelling =>
                throw Refused(FlowRefusals.NotPausable, "The workflow instance '" + instanceId + "' is " + FlowTelemetry.StatusName(stored.Status) + " and cannot be paused"),
            WorkflowStatus.Running or WorkflowStatus.Waiting =>
                await InstanceSave.SaveAsync(this.state, this.time, stored, stored with { Status = WorkflowStatus.Paused, Code = reasonCode }, cancellationToken),
            WorkflowStatus.Paused or WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled => stored,
            _ => throw new InvalidOperationException("The stored instance has a status this engine does not know."),
        };
    }

    private async Task<WorkflowInstance?> CancelCoreAsync(IWorkflow workflow, string instanceId, string reasonCode, CancellationToken cancellationToken)
    {
        var stored = await this.FindExistingAsync(instanceId, cancellationToken);
        DefinitionCheck.AgainstInstance(workflow, stored);

        return stored.Status switch
        {
            WorkflowStatus.Failing =>
                throw Refused(FlowRefusals.NotResumable, "The workflow instance '" + instanceId + "' is failing and cannot be cancelled"),
            WorkflowStatus.Running or WorkflowStatus.Waiting or WorkflowStatus.Paused =>
                await this.walk.RunAsync(
                    workflow,
                    await InstanceSave.SaveAsync(this.state, this.time, stored, stored with { Status = WorkflowStatus.Cancelling, Code = reasonCode, IsStepInFlight = false }, cancellationToken),
                    WorkflowStatus.Cancelled,
                    cancellationToken),
            WorkflowStatus.Cancelling => await this.walk.RunAsync(workflow, stored, WorkflowStatus.Cancelled, cancellationToken),
            WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled => stored,
            _ => throw new InvalidOperationException("The stored instance has a status this engine does not know."),
        };
    }

    private async Task<WorkflowInstance?> CompensateCoreAsync(IWorkflow workflow, string instanceId, CancellationToken cancellationToken)
    {
        var stored = await this.FindExistingAsync(instanceId, cancellationToken);
        DefinitionCheck.AgainstInstance(workflow, stored);

        return stored.Status switch
        {
            WorkflowStatus.Failing => await this.walk.RunAsync(workflow, stored, WorkflowStatus.Failed, cancellationToken),
            WorkflowStatus.Cancelling => await this.walk.RunAsync(workflow, stored, WorkflowStatus.Cancelled, cancellationToken),
            WorkflowStatus.Running or WorkflowStatus.Waiting or WorkflowStatus.Paused or WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled => stored,
            _ => throw new InvalidOperationException("The stored instance has a status this engine does not know."),
        };
    }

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
