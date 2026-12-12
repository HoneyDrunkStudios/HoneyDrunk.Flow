using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.Logging;

namespace HoneyDrunk.Flow;

/// <summary>
/// The compensation walk (ADR-0024 D6): the completed steps in reverse order, each compensated once and saved on its
/// own. A compensation that throws stops the walk where it is, so a later <c>CompensateAsync</c> continues from there.
/// </summary>
/// <param name="state">The durable state of the instances.</param>
/// <param name="time">The clock that stamps each compensation.</param>
/// <param name="activities">The telemetry activity factory.</param>
/// <param name="logger">The logger.</param>
internal sealed class CompensationWalk(IWorkflowState state, TimeProvider time, ITelemetryActivityFactory activities, ILogger logger)
{
    /// <summary>
    /// Walks an instance that is <see cref="WorkflowStatus.Failing"/> or <see cref="WorkflowStatus.Cancelling"/>. A step
    /// without a compensation, or whose record already has a compensated instant, is passed over and its record is left
    /// as it is. The caller's cancellation propagates; any other exception from a compensation ends the walk.
    /// </summary>
    /// <param name="workflow">The definition; its steps match the instance's completed records by position.</param>
    /// <param name="instance">The instance as stored, carrying the failure or cancel code.</param>
    /// <param name="finalStatus">The status to save when every compensation has run.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The instance as last saved: in <paramref name="finalStatus"/> when the walk finished, otherwise as it stopped.</returns>
    public async Task<WorkflowInstance> RunAsync(IWorkflow workflow, WorkflowInstance instance, WorkflowStatus finalStatus, CancellationToken cancellationToken)
    {
        var code = instance.Code ?? throw new InvalidOperationException("An instance that is failing or cancelling holds its code.");
        for (var index = instance.Steps.Count - 1; index >= 0; index--)
        {
            var record = instance.Steps[index];
            var compensation = workflow.Steps[index].Compensation;
            if (compensation is null || record.CompensatedAt is not null)
            {
                continue;
            }

            var context = new CompensationContext(instance.InstanceId, instance.WorkflowName, record.Name, record.Output, code, instance.CorrelationId, record.ExecutionId);
            if (!await this.TryCompensateAsync(compensation, context, instance.WorkflowVersion, cancellationToken))
            {
                return instance;
            }

            var steps = instance.Steps.ToArray();
            steps[index] = record with { CompensatedAt = time.GetUtcNow() };
            instance = await InstanceSave.SaveAsync(state, time, instance, instance with { Steps = steps }, cancellationToken);
        }

        return await InstanceSave.SaveAsync(state, time, instance, instance with { Status = finalStatus }, cancellationToken);
    }

    /// <summary>
    /// Calls one compensation in its own activity. It ends <c>success</c> when the compensation returns, <c>error</c>
    /// when it throws (logged as a warning by the exception's type name only) and <c>cancelled</c> when the caller cancels.
    /// </summary>
    private async Task<bool> TryCompensateAsync(ICompensation compensation, CompensationContext context, int workflowVersion, CancellationToken cancellationToken)
    {
        using var activity = FlowTelemetry.StartCompensation(activities, context, workflowVersion);
        try
        {
            await compensation.CompensateAsync(context, cancellationToken);
            activity?.SetTag(FlowTelemetry.Outcome, FlowTelemetry.Success);
            FlowLog.CompensationRan(logger, context.InstanceId, context.WorkflowName, workflowVersion, context.StepName, FlowTelemetry.Success);
            return true;
        }
        catch (Exception x) when (!FlowTelemetry.IsCallerCancellation(x, cancellationToken))
        {
            activity?.SetTag(FlowTelemetry.Outcome, FlowTelemetry.Error);
            FlowLog.CompensationRan(logger, context.InstanceId, context.WorkflowName, workflowVersion, context.StepName, FlowTelemetry.Error);
            FlowLog.CompensationFailed(logger, context.InstanceId, context.WorkflowName, workflowVersion, context.StepName, x.GetType().Name);
            return false;
        }
        catch (OperationCanceledException)
        {
            activity?.SetTag(FlowTelemetry.Outcome, FlowTelemetry.Cancelled);
            FlowLog.CompensationRan(logger, context.InstanceId, context.WorkflowName, workflowVersion, context.StepName, FlowTelemetry.Cancelled);
            throw;
        }
    }
}
