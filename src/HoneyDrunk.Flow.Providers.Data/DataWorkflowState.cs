using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>
/// A durable <see cref="IWorkflowState"/> over HoneyDrunk.Data's Entity Framework layer. Workflow instances
/// survive a restart and are shared by every host on one database. Each call opens a context of its own and
/// tracks nothing. A save is one conditional <c>UPDATE</c> that never loads the row first; a create is one insert
/// (a refused one is followed by one read by key) that answers false when the row with that id exists. It gives
/// the same answers as the in-memory provider. It starts no activity and logs nothing (the runtime wraps it), and
/// no exception or message it makes carries an instance's input or a step's output.
/// </summary>
/// <remarks>
/// Register it with <c>AddFlowDataProvider</c> and compose it behind the HoneyDrunk.Flow runtime with
/// <c>AddHoneyDrunkFlow&lt;DataWorkflowState&gt;</c>, in either order. One engine call per instance at a time is the
/// host's duty, pause and cancel included: calls that overlap take the instance over from each other, the call that saved
/// last wins, and the other loses the compare-and-set at its next save.
/// </remarks>
public sealed class DataWorkflowState : IWorkflowState
{
    private readonly WorkflowDataService instances;

    /// <summary>Initializes a new instance of the <see cref="DataWorkflowState"/> class.</summary>
    /// <param name="instances">The data service.</param>
    internal DataWorkflowState(WorkflowDataService instances)
    {
        this.instances = instances ?? throw new ArgumentNullException(nameof(instances));
    }

    /// <inheritdoc />
    public Task<WorkflowInstance?> FindAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instanceId);
        cancellationToken.ThrowIfCancellationRequested();
        return this.instances.FindAsync(instanceId, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> TryCreateAsync(WorkflowInstance instance, CancellationToken cancellationToken = default)
    {
        var toStore = WorkflowStateRules.ForCreate(instance);
        cancellationToken.ThrowIfCancellationRequested();
        return this.instances.TryCreateAsync(toStore, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> TrySaveAsync(WorkflowInstance instance, long expectedRevision, CancellationToken cancellationToken = default)
    {
        var toStore = WorkflowStateRules.ForSave(instance, expectedRevision);
        cancellationToken.ThrowIfCancellationRequested();
        return this.instances.TrySaveAsync(toStore, expectedRevision, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> DeleteAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instanceId);
        cancellationToken.ThrowIfCancellationRequested();
        return this.instances.DeleteAsync(instanceId, cancellationToken);
    }
}
