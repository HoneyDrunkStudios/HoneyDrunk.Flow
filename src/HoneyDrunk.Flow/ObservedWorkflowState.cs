using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Kernel.Abstractions.Telemetry;

namespace HoneyDrunk.Flow;

/// <summary>
/// The runtime's <see cref="IWorkflowState"/>: it wraps the host's provider and runs each call in one
/// <c>flow.state</c> activity tagged with metadata only. It changes no result, passes the caller's token through and
/// swallows nothing. Only the caller's cancellation is tagged <c>cancelled</c>; any other exception is tagged
/// <c>error</c> and rethrown unchanged. A compare-and-set that answers false is a provider that answered, so
/// <c>success</c>.
/// </summary>
internal sealed class ObservedWorkflowState : IWorkflowState
{
    private readonly IWorkflowState inner;
    private readonly string providerName;
    private readonly ITelemetryActivityFactory telemetry;

    /// <summary>Initializes a new instance of the <see cref="ObservedWorkflowState"/> class.</summary>
    /// <param name="inner">The provider.</param>
    /// <param name="providerName">The provider's type name, for telemetry.</param>
    /// <param name="telemetry">The activity factory.</param>
    public ObservedWorkflowState(IWorkflowState inner, string providerName, ITelemetryActivityFactory telemetry)
    {
        this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
        this.providerName = string.IsNullOrWhiteSpace(providerName) ? throw new ArgumentException("A provider name is required.", nameof(providerName)) : providerName;
        this.telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
    }

    /// <inheritdoc />
    public Task<WorkflowInstance?> FindAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instanceId);
        return this.RunAsync(FlowTelemetry.FindOperation, instanceId, () => this.inner.FindAsync(instanceId, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> TryCreateAsync(WorkflowInstance instance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return this.RunAsync(FlowTelemetry.CreateOperation, instance.InstanceId, () => this.inner.TryCreateAsync(instance, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> TrySaveAsync(WorkflowInstance instance, long expectedRevision, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return this.RunAsync(FlowTelemetry.SaveOperation, instance.InstanceId, () => this.inner.TrySaveAsync(instance, expectedRevision, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> DeleteAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instanceId);
        return this.RunAsync(FlowTelemetry.DeleteOperation, instanceId, () => this.inner.DeleteAsync(instanceId, cancellationToken), cancellationToken);
    }

    private async Task<T> RunAsync<T>(string operation, string instanceId, Func<Task<T>> call, CancellationToken cancellationToken)
    {
        using var activity = FlowTelemetry.StartState(this.telemetry, operation, instanceId, this.providerName);
        try
        {
            var result = await call();
            activity?.SetTag(FlowTelemetry.Outcome, FlowTelemetry.Success);
            return result;
        }
        catch (Exception error) when (!FlowTelemetry.IsCallerCancellation(error, cancellationToken))
        {
            activity?.SetTag(FlowTelemetry.Outcome, FlowTelemetry.Error);
            throw;
        }
        catch (OperationCanceledException)
        {
            activity?.SetTag(FlowTelemetry.Outcome, FlowTelemetry.Cancelled);
            throw;
        }
    }
}
