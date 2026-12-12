using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow;

/// <summary>Maps a stored instance to the snapshot a caller sees. A snapshot never carries an input, an output or a payload.</summary>
internal static class InstanceSnapshots
{
    /// <summary>Makes the snapshot of an instance: its status, the name of the step it rests on and its code.</summary>
    /// <param name="instance">The instance.</param>
    /// <returns>The snapshot.</returns>
    public static WorkflowSnapshot From(WorkflowInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return new WorkflowSnapshot(
            instance.InstanceId,
            instance.WorkflowName,
            instance.WorkflowVersion,
            instance.Status,
            instance.CurrentStepName,
            instance.Code,
            instance.ModifiedAt);
    }
}
