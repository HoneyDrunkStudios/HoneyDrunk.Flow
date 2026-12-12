namespace HoneyDrunk.Flow.Abstractions;

/// <summary>
/// The durable state a provider keeps for workflow instances (ADR-0024 D3, invariant 155). It finds,
/// creates, saves and deletes one <see cref="WorkflowInstance"/> by id; a save is a compare-and-set on the revision.
/// </summary>
public interface IWorkflowState
{
    /// <summary>Reads an instance.</summary>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The instance, or null when none has the id.</returns>
    Task<WorkflowInstance?> FindAsync(string instanceId, CancellationToken cancellationToken = default);

    /// <summary>Creates an instance.</summary>
    /// <param name="instance">The instance, at revision 1.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>True when created; false when an instance with the id already exists.</returns>
    Task<bool> TryCreateAsync(WorkflowInstance instance, CancellationToken cancellationToken = default);

    /// <summary>Saves an instance when the stored revision is the one the caller read.</summary>
    /// <param name="instance">The instance, carrying the revision after the save.</param>
    /// <param name="expectedRevision">The revision the caller read.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>True when saved; false when the instance is missing or its stored revision differs.</returns>
    Task<bool> TrySaveAsync(WorkflowInstance instance, long expectedRevision, CancellationToken cancellationToken = default);

    /// <summary>Deletes an instance.</summary>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>True when an instance was deleted; false when none had the id.</returns>
    Task<bool> DeleteAsync(string instanceId, CancellationToken cancellationToken = default);
}
