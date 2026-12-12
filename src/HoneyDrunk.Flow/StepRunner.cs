using HoneyDrunk.Flow.Abstractions;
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
internal sealed class StepRunner(IWorkflowState state, TimeProvider time, CompensationWalk walk)
{
    /// <summary>
    /// Runs from the instance's current step. Only the first step executed gets the interrupted flag; the signal goes to
    /// every execution of the first step (its retries included) and to no later step. The retry budget is this call's: a
    /// step is executed at most <see cref="StepRetry.MaxAttempts"/> times, with <see cref="StepRetry.Delay"/> between
    /// executions, while the stored attempt counts every execution.
    /// </summary>
    /// <param name="workflow">The definition.</param>
    /// <param name="instance">The instance as stored.</param>
    /// <param name="signal">The signal for the first step, if any.</param>
    /// <param name="wasInterrupted">Whether the first step was left in flight.</param>
    /// <param name="cancellationToken">The caller's cancellation; it propagates and nothing more is saved.</param>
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

            var result = await ExecuteAsync(step, context, cancellationToken);
            switch (result.Outcome)
            {
                case StepOutcome.Completed:
                    instance = await this.CompleteStepAsync(workflow, running, context, result, cancellationToken);
                    if (instance.Status == WorkflowStatus.Completed)
                    {
                        return instance;
                    }

                    signal = null;
                    executions = 0;
                    break;

                case StepOutcome.Waiting:
                    return await InstanceSave.SaveAsync(
                        state,
                        time,
                        running,
                        running with { Status = WorkflowStatus.Waiting, Code = result.Code, IsStepInFlight = false },
                        cancellationToken);

                default:
                    if (executions >= step.Retry.MaxAttempts)
                    {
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

    /// <summary>The failing step has no record and is not compensated: save Failing, walk the completed steps, end Failed.</summary>
    private async Task<WorkflowInstance> FailAsync(IWorkflow workflow, WorkflowInstance running, string? code, CancellationToken cancellationToken)
    {
        var failing = await InstanceSave.SaveAsync(
            state,
            time,
            running,
            running with { Status = WorkflowStatus.Failing, Code = code ?? FlowCodes.StepThrew, IsStepInFlight = false },
            cancellationToken);
        return await walk.RunAsync(workflow, failing, WorkflowStatus.Failed, cancellationToken);
    }

    /// <summary>Records the step's output, moves to the next step and saves; after the last step the instance is completed.</summary>
    private Task<WorkflowInstance> CompleteStepAsync(IWorkflow workflow, WorkflowInstance running, StepContext context, StepResult result, CancellationToken cancellationToken)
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
            Guid.CreateVersion7(time.GetUtcNow()).ToString("N", CultureInfo.InvariantCulture),
            running.Attempt,
            wasInterrupted,
            running.Input,
            outputs,
            signal,
            running.CorrelationId,
            causation);
    }
}
