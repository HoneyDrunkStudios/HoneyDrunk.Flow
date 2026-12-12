using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace HoneyDrunk.Flow;

/// <summary>
/// The in-process engine (ADR-0024 D14). It runs a definition's steps in order, saves the instance before and
/// after every step, rests when a step asks to wait and resumes on a host's signal. A host makes one engine call
/// per instance at a time; a second call loses the compare-and-set and throws
/// <see cref="WorkflowConflictException"/> (ADR-0024 D13).
/// </summary>
/// <param name="state">The durable state of the instances.</param>
/// <param name="time">The clock every timestamp and execution id comes from.</param>
/// <param name="activities">The telemetry activity factory.</param>
/// <param name="logger">The logger.</param>
internal sealed class WorkflowEngine(IWorkflowState state, TimeProvider time, ITelemetryActivityFactory activities, ILogger<WorkflowEngine> logger) : IWorkflowEngine
{
    private readonly IWorkflowState state = state ?? throw new ArgumentNullException(nameof(state));
    private readonly TimeProvider time = time ?? throw new ArgumentNullException(nameof(time));
    private readonly ITelemetryActivityFactory activities = activities ?? throw new ArgumentNullException(nameof(activities));
    private readonly ILogger<WorkflowEngine> logger = logger ?? throw new ArgumentNullException(nameof(logger));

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
                ? await this.RunAsync(workflow, created, null, false, cancellationToken)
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

        var stored = await this.state.FindAsync(instanceId, cancellationToken)
            ?? throw Refused(FlowRefusals.UnknownInstance, "The workflow instance '" + instanceId + "' does not exist");
        DefinitionCheck.AgainstInstance(workflow, stored);

        var result = stored.Status switch
        {
            WorkflowStatus.Failing or WorkflowStatus.Cancelling =>
                throw Refused(FlowRefusals.NotResumable, "The workflow instance '" + instanceId + "' is " + stored.Status.ToString().ToLowerInvariant() + " and cannot be resumed"),
            WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled => stored,
            WorkflowStatus.Running or WorkflowStatus.Waiting or WorkflowStatus.Paused =>
                await this.RunAsync(workflow, stored, signal, stored.IsStepInFlight, cancellationToken),
            _ => throw new InvalidOperationException("The stored instance has a status this engine does not know."),
        };

        FlowLog.Operation(this.logger, FlowTelemetry.ResumeOperation, result.InstanceId, result.Status);
        return InstanceSnapshots.From(result);
    }

    /// <inheritdoc />
    public Task<WorkflowSnapshot> PauseAsync(string instanceId, string reasonCode, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Pausing an instance is built with retries and compensation.");

    /// <inheritdoc />
    public Task<WorkflowSnapshot> CancelAsync(IWorkflow workflow, string instanceId, string reasonCode, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Cancelling an instance is built with retries and compensation.");

    /// <inheritdoc />
    public Task<WorkflowSnapshot> CompensateAsync(IWorkflow workflow, string instanceId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Compensation is built with retries and failure.");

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

    /// <summary>
    /// Runs one step. A step that throws, other than the caller's cancellation, or answers nothing is a failed
    /// step with the code <see cref="FlowCodes.StepThrew"/>; the exception is not kept, as it may hold a payload.
    /// </summary>
    private static async Task<StepResult> ExecuteAsync(IWorkflowStep step, StepContext context, CancellationToken cancellationToken)
    {
        try
        {
            return await step.ExecuteAsync(context, cancellationToken) ?? StepResult.Failed(FlowCodes.StepThrew);
        }
        catch (Exception x) when (!(x is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            return StepResult.Failed(FlowCodes.StepThrew);
        }
    }

    /// <summary>The one place a failed step goes. Retries, the failing status and the compensation walk are built here.</summary>
    private static WorkflowInstance FailStep(string? code) =>
        throw new NotImplementedException("A failed step (" + code + ") is handled by retries and compensation.");

    /// <summary>
    /// Runs the current step and every step after it until one asks to wait or the last completes. Only the first
    /// step executed gets the signal and the interrupted flag. Each step is saved in flight before it runs and
    /// saved again after it reports; a lost compare-and-set throws and nothing is retried.
    /// </summary>
    private async Task<WorkflowInstance> RunAsync(IWorkflow workflow, WorkflowInstance instance, WorkflowSignal? signal, bool wasInterrupted, CancellationToken cancellationToken)
    {
        while (true)
        {
            var step = workflow.Steps[instance.CurrentStep];
            var running = await this.SaveAsync(
                instance,
                instance with
                {
                    Status = WorkflowStatus.Running,
                    Code = null,
                    IsStepInFlight = true,
                    Attempt = instance.Attempt + 1,
                },
                cancellationToken);

            var context = this.ContextFor(running, signal, wasInterrupted);
            signal = null;
            wasInterrupted = false;

            var result = await ExecuteAsync(step, context, cancellationToken);
            switch (result.Outcome)
            {
                case StepOutcome.Completed:
                    instance = await this.CompleteStepAsync(workflow, running, context, result, cancellationToken);
                    if (instance.Status == WorkflowStatus.Completed)
                    {
                        return instance;
                    }

                    break;

                case StepOutcome.Waiting:
                    return await this.SaveAsync(
                        running,
                        running with { Status = WorkflowStatus.Waiting, Code = result.Code, IsStepInFlight = false },
                        cancellationToken);

                default:
                    return FailStep(result.Code);
            }
        }
    }

    /// <summary>Records the step's output, moves to the next step and saves; after the last step the instance is completed.</summary>
    private Task<WorkflowInstance> CompleteStepAsync(IWorkflow workflow, WorkflowInstance running, StepContext context, StepResult result, CancellationToken cancellationToken)
    {
        var record = new StepRecord(context.StepName, context.ExecutionId, result.Output, this.time.GetUtcNow(), null);
        var next = running.CurrentStep + 1;
        var isLast = next == workflow.Steps.Count;
        return this.SaveAsync(
            running,
            running with
            {
                Status = isLast ? WorkflowStatus.Completed : WorkflowStatus.Running,
                Steps = [.. running.Steps, record],
                CurrentStep = next,
                CurrentStepName = isLast ? null : workflow.Steps[next].Name,
                Attempt = 0,
                IsStepInFlight = false,
                Code = null,
            },
            cancellationToken);
    }

    private StepContext ContextFor(WorkflowInstance running, WorkflowSignal? signal, bool wasInterrupted)
    {
        var outputs = running.Steps.ToDictionary(record => record.Name, record => record.Output, StringComparer.Ordinal);
        var causation = running.CurrentStep == 0 ? running.CausationId : running.Steps[running.CurrentStep - 1].ExecutionId;
        return new StepContext(
            running.InstanceId,
            running.WorkflowName,
            running.CurrentStepName ?? throw new InvalidOperationException("A running instance names its current step."),
            Guid.CreateVersion7(this.time.GetUtcNow()).ToString("N", CultureInfo.InvariantCulture),
            running.Attempt,
            wasInterrupted,
            running.Input,
            outputs,
            signal,
            running.CorrelationId,
            causation);
    }

    /// <summary>Saves the next revision of an instance; a lost compare-and-set throws.</summary>
    private async Task<WorkflowInstance> SaveAsync(WorkflowInstance previous, WorkflowInstance next, CancellationToken cancellationToken)
    {
        var toSave = next with { ModifiedAt = this.time.GetUtcNow(), Revision = previous.Revision + 1 };
        return await this.state.TrySaveAsync(toSave, previous.Revision, cancellationToken)
            ? toSave
            : throw new WorkflowConflictException(previous.InstanceId);
    }

    /// <summary>Answers a start whose create lost: the instance the other caller made is the answer.</summary>
    private async Task<WorkflowInstance> FindWinnerAsync(IWorkflow workflow, string instanceId, CancellationToken cancellationToken)
    {
        var winner = await this.state.FindAsync(instanceId, cancellationToken) ?? throw new WorkflowConflictException(instanceId);
        DefinitionCheck.AgainstInstance(workflow, winner);
        return winner;
    }
}
