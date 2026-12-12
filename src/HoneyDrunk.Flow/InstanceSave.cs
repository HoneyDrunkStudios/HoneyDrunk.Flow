using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow;

/// <summary>The one way the engine saves an instance: the next revision, stamped by the engine's clock, through the compare-and-set.</summary>
internal static class InstanceSave
{
    /// <summary>Saves the next revision of an instance; a lost compare-and-set throws and nothing is retried.</summary>
    /// <param name="state">The state to save to.</param>
    /// <param name="time">The clock that stamps <see cref="WorkflowInstance.ModifiedAt"/>.</param>
    /// <param name="previous">The instance as stored.</param>
    /// <param name="next">The instance to store; its modified instant and revision are set here.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The instance as saved.</returns>
    /// <exception cref="WorkflowConflictException">The stored revision is no longer the one read.</exception>
    public static async Task<WorkflowInstance> SaveAsync(IWorkflowState state, TimeProvider time, WorkflowInstance previous, WorkflowInstance next, CancellationToken cancellationToken)
    {
        var toSave = next with { ModifiedAt = time.GetUtcNow(), Revision = previous.Revision + 1 };
        return await state.TrySaveAsync(toSave, previous.Revision, cancellationToken)
            ? toSave
            : throw new WorkflowConflictException(previous.InstanceId);
    }
}
