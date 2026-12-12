using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow.Providers;

/// <summary>
/// The state rules every provider shares: what a created instance and a saved instance must carry, which
/// fields a save may not change, and how a clock that ran backward is held. Each provider assembly links this
/// one source file in, so the rules live in one place and add no public API. The checks do no I/O and no
/// message echoes an input, an output or an id (ADR-0024 D10).
/// </summary>
internal static class WorkflowStateRules
{
    /// <summary>Checks an instance offered for creation and holds its modification time at its creation time when the clock ran backward.</summary>
    /// <param name="instance">The instance, which must be at revision 1.</param>
    /// <returns>The instance to store.</returns>
    /// <exception cref="ArgumentNullException">The instance is null.</exception>
    /// <exception cref="ArgumentException">The revision is not 1.</exception>
    internal static WorkflowInstance ForCreate(WorkflowInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return instance.Revision == 1
            ? ClampModifiedAt(instance)
            : throw new ArgumentException("A created instance must be at revision 1.", nameof(instance));
    }

    /// <summary>Checks an instance offered for a save against the revision the caller read, and holds its modification time at its creation time when the clock ran backward.</summary>
    /// <param name="instance">The instance, which must carry the expected revision plus one.</param>
    /// <param name="expectedRevision">The revision the caller read.</param>
    /// <returns>The instance to store.</returns>
    /// <exception cref="ArgumentNullException">The instance is null.</exception>
    /// <exception cref="ArgumentException">The instance does not carry the expected revision plus one.</exception>
    internal static WorkflowInstance ForSave(WorkflowInstance instance, long expectedRevision)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return instance.Revision - 1 == expectedRevision
            ? ClampModifiedAt(instance)
            : throw new ArgumentException("A saved instance must carry the expected revision plus one.", nameof(instance));
    }

    /// <summary>Checks that a save keeps the identity fields of the stored instance: its workflow name, its workflow version and its creation instant.</summary>
    /// <param name="stored">The stored instance, at the revision the caller read.</param>
    /// <param name="instance">The instance offered.</param>
    /// <exception cref="ArgumentException">A save changed the workflow name, the workflow version or the creation instant.</exception>
    internal static void CheckSameIdentity(WorkflowInstance stored, WorkflowInstance instance)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(instance);
        if (!string.Equals(stored.WorkflowName, instance.WorkflowName, StringComparison.Ordinal)
            || stored.WorkflowVersion != instance.WorkflowVersion
            || stored.CreatedAt != instance.CreatedAt)
        {
            throw new ArgumentException("A save may not change the workflow name, the workflow version or the creation instant.", nameof(instance));
        }
    }

    private static WorkflowInstance ClampModifiedAt(WorkflowInstance instance) =>
        instance.ModifiedAt < instance.CreatedAt ? instance with { ModifiedAt = instance.CreatedAt } : instance;
}
