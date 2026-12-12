namespace HoneyDrunk.Flow.Abstractions;

/// <summary>The engine lost the compare-and-set on an instance because another caller saved it first. The message names the instance id only.</summary>
public sealed class WorkflowConflictException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="WorkflowConflictException"/> class.</summary>
    public WorkflowConflictException()
        : base("A workflow instance was changed by another caller.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WorkflowConflictException"/> class.</summary>
    /// <param name="instanceId">The id of the instance whose save was lost.</param>
    public WorkflowConflictException(string instanceId)
        : base("The workflow instance '" + instanceId + "' was changed by another caller.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WorkflowConflictException"/> class.</summary>
    /// <param name="instanceId">The id of the instance whose save was lost.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public WorkflowConflictException(string instanceId, Exception innerException)
        : base("The workflow instance '" + instanceId + "' was changed by another caller.", innerException)
    {
    }
}
