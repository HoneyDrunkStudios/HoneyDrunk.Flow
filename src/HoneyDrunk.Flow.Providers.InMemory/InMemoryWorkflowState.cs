using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow.Providers.InMemory;

/// <summary>
/// A thread-safe, in-memory <see cref="IWorkflowState"/> for tests and local development. One lock guards the
/// store, so a create and a save are atomic. Ids match exactly (ordinal, case-sensitive). The stored records are
/// immutable (their members are strings, numbers, enums, instants, a cloned <see cref="System.Text.Json.JsonElement"/>
/// and a read-only list of immutable records), so a caller holding an instance it passed in or got back can
/// neither see nor cause a change in the store. State is lost with the process; not for production composition.
/// </summary>
public sealed class InMemoryWorkflowState : IWorkflowState
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, WorkflowInstance> instances = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public Task<WorkflowInstance?> FindAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instanceId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (this.gate)
        {
            return Task.FromResult(this.instances.GetValueOrDefault(instanceId));
        }
    }

    /// <inheritdoc />
    public Task<bool> TryCreateAsync(WorkflowInstance instance, CancellationToken cancellationToken = default)
    {
        var toStore = WorkflowStateRules.ForCreate(instance);
        cancellationToken.ThrowIfCancellationRequested();
        lock (this.gate)
        {
            return Task.FromResult(this.instances.TryAdd(toStore.InstanceId, toStore));
        }
    }

    /// <inheritdoc />
    public Task<bool> TrySaveAsync(WorkflowInstance instance, long expectedRevision, CancellationToken cancellationToken = default)
    {
        var toStore = WorkflowStateRules.ForSave(instance, expectedRevision);
        cancellationToken.ThrowIfCancellationRequested();
        lock (this.gate)
        {
            if (!this.instances.TryGetValue(toStore.InstanceId, out var stored) || stored.Revision != expectedRevision)
            {
                return Task.FromResult(false);
            }

            WorkflowStateRules.CheckSameIdentity(stored, toStore);
            this.instances[toStore.InstanceId] = toStore;
            return Task.FromResult(true);
        }
    }

    /// <inheritdoc />
    public Task<bool> DeleteAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instanceId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (this.gate)
        {
            return Task.FromResult(this.instances.Remove(instanceId));
        }
    }
}
