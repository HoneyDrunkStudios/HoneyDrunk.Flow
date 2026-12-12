using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace HoneyDrunk.Flow;

/// <summary>
/// The run loop: runs the current step and every step after it until one asks to wait, the last completes, or a step
/// fails past its retries and the compensation walk ends the instance as failed. Each execution of a step is saved in
/// flight before it runs; a lost compare-and-set throws and nothing is retried.
/// </summary>
/// <param name="state">The durable state of the instances.</param>
/// <param name="time">The clock every timestamp, delay and execution id comes from.</param>
/// <param name="walk">The compensation walk that ends a failed instance.</param>
/// <param name="activities">The telemetry activity factory.</param>
/// <param name="logger">The logger.</param>
internal sealed class StepRunner(IWorkflowState state, TimeProvider time, CompensationWalk walk, ITelemetryActivityFactory activities, ILogger logger)
{
    /// <summary>
    /// Runs from the instance's current step. Only the first step executed gets the interrupted flag; the signal goes to
    /// every execution of the first step (its retries included) and to no later step. The retry budget is this call's: a
    /// step is executed at most <see cref="StepRetry.MaxAttempts"/> times, with <see cref="StepRetry.Delay"/> between
    /// executions, while the stored attempt counts every execution. A step that has reported (completed, waiting, or
    /// failed with its retries used) has its outcome saved whatever the caller's token says, because the step's work is
    /// already done; the call then ends cancelled before the next step starts or the instance is returned. The trade is that
    /// this save does not observe the token, so it is bounded only by the state provider's own timeouts.
    /// </summary>
    /// <param name="workflow">The definition.</param>
    /// <param name="instance">The instance as stored.</param>
    /// <param name="signal">The signal for the first step, if any.</param>
    /// <param name="wasInterrupted">Whether the first step was left in flight.</param>
    /// <param name="cancellationToken">
    /// The caller's cancellation; it propagates. It reaches the in-flight save, the retry delay and the step itself, but
    /// not the save that records a reported outcome.
    /// </param>
    /// <returns>The instance as last saved.</returns>
    public async Task<WorkflowInstance> RunAsync(IWorkflow workflow, WorkflowInstance instance, WorkflowSignal? signal, bool wasInterrupted, CancellationToken cancellationToken)
    {
        var executions = 0;
        while (true)
        {
            var step = workflow.Steps[instance.CurrentStep];
            var running = await InstanceSave.SaveAsync(
                state,
                time,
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
            wasInterrupted = false;
            executions++;

            var executed = await this.ExecuteAsync(workflow, step, context, cancellationToken);
            var result = executed.Result;
            switch (result.Outcome)
            {
                case StepOutcome.Completed:
                    instance = await this.CompleteStepAsync(workflow, running, context, result);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (instance.Status == WorkflowStatus.Completed)
                    {
                        return instance;
                    }

                    signal = null;
                    executions = 0;
                    break;

                case StepOutcome.Waiting:
                    var waiting = await InstanceSave.SaveAsync(
                        state,
                        time,
                        running,
                        running with { Status = WorkflowStatus.Waiting, Code = result.Code, IsStepInFlight = false },
                        CancellationToken.None);
                    cancellationToken.ThrowIfCancellationRequested();
                    return waiting;

                default:
                    if (executions >= step.Retry.MaxAttempts)
                    {
                        FlowLog.StepFailedItsBudget(logger, running.InstanceId, running.WorkflowName, running.WorkflowVersion, context.StepName, context.Attempt, result.Code, executed.ExceptionType);
                        return await this.FailAsync(workflow, running, result.Code, cancellationToken);
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    if (step.Retry.Delay > TimeSpan.Zero)
                    {
                        await Task.Delay(step.Retry.Delay, time, cancellationToken);
                    }

                    instance = running;
                    break;
            }
        }
    }

    /// <summary>
    /// Runs one step in its own activity. A step that throws, other than the caller's cancellation, or answers nothing is
    /// a failed step with the code <see cref="FlowCodes.StepThrew"/>; the exception is not kept beyond its type name, as
    /// its message may hold a payload. The activity ends <c>success</c> for a completed or waiting step, <c>error</c> for a
    /// failed one and <c>cancelled</c> when the caller cancels.
    /// </summary>
    private async Task<Executed> ExecuteAsync(IWorkflow workflow, IWorkflowStep step, StepContext context, CancellationToken cancellationToken)
    {
        using var activity = FlowTelemetry.StartStep(activities, context, workflow.Version);
        try
        {
            var result = await step.ExecuteAsync(context, cancellationToken) ?? StepResult.Failed(FlowCodes.StepThrew);
            return this.Ended(activity, workflow, context, result, null);
        }
        catch (Exception x) when (!FlowTelemetry.IsCallerCancellation(x, cancellationToken))
        {
            return this.Ended(activity, workflow, context, StepResult.Failed(FlowCodes.StepThrew), x.GetType().Name);
        }
        catch (OperationCanceledException)
        {
            activity?.SetTag(FlowTelemetry.Outcome, FlowTelemetry.Cancelled);
            FlowLog.StepExecuted(logger, context.InstanceId, context.WorkflowName, workflow.Version, context.StepName, context.Attempt, null, FlowTelemetry.Cancelled);
            throw;
        }
    }

    private Executed Ended(System.Diagnostics.Activity? activity, IWorkflow workflow, StepContext context, StepResult result, string? exceptionType)
    {
        var outcome = result.Outcome == StepOutcome.Failed ? FlowTelemetry.Error : FlowTelemetry.Success;
        activity?.SetTag(FlowTelemetry.Code, result.Code);
        activity?.SetTag(FlowTelemetry.Outcome, outcome);
        FlowLog.StepExecuted(logger, context.InstanceId, context.WorkflowName, workflow.Version, context.StepName, context.Attempt, result.Code, outcome);
        return new Executed(result, exceptionType);
    }

    /// <summary>
    /// The failing step has no record and is not compensated: save Failing (whatever the caller's token says, as the step
    /// has reported), stop there if the caller cancelled, otherwise walk the completed steps and end Failed.
    /// </summary>
    private async Task<WorkflowInstance> FailAsync(IWorkflow workflow, WorkflowInstance running, string? code, CancellationToken cancellationToken)
    {
        var failing = await InstanceSave.SaveAsync(
            state,
            time,
            running,
            running with { Status = WorkflowStatus.Failing, Code = code ?? FlowCodes.StepThrew, IsStepInFlight = false },
            CancellationToken.None);
        cancellationToken.ThrowIfCancellationRequested();
        return await walk.RunAsync(workflow, failing, WorkflowStatus.Failed, cancellationToken);
    }

    /// <summary>
    /// Records the step's output, moves to the next step and saves; after the last step the instance is completed. The
    /// step has reported, so the save does not take the caller's token.
    /// </summary>
    private Task<WorkflowInstance> CompleteStepAsync(IWorkflow workflow, WorkflowInstance running, StepContext context, StepResult result)
    {
        var record = new StepRecord(context.StepName, context.ExecutionId, result.Output, time.GetUtcNow(), null);
        var next = running.CurrentStep + 1;
        var isLast = next == workflow.Steps.Count;
        return InstanceSave.SaveAsync(
            state,
            time,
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
            CancellationToken.None);
    }

    private StepContext ContextFor(WorkflowInstance running, WorkflowSignal? signal, bool wasInterrupted)
    {
        var outputs = running.Steps.ToDictionary(record => record.Name, record => record.Output, StringComparer.Ordinal);
        var causation = running.CurrentStep == 0 ? running.CausationId : running.Steps[running.CurrentStep - 1].ExecutionId;
        return new StepContext(
            running.InstanceId,
            running.WorkflowName,
            running.CurrentStepName ?? throw new InvalidOperationException("A running instance names its current step."),
            Guid.CreateVersion7(time.GetUtcNow()).ToString("N", CultureInfo.InvariantCulture),
            running.Attempt,
            wasInterrupted,
            running.Input,
            outputs,
            signal,
            running.CorrelationId,
            causation);
    }

    /// <summary>What one execution of a step answered, and the type name of the exception that made it a failure, if one did.</summary>
    /// <param name="Result">The step's result.</param>
    /// <param name="ExceptionType">The exception's type name, or null when the step returned.</param>
    private sealed record Executed(StepResult Result, string? ExceptionType);
}
