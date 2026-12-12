namespace HoneyDrunk.Flow.Abstractions;

/// <summary>Where a workflow instance stands. The numbers are part of the frozen shape.</summary>
public enum WorkflowStatus
{
    /// <summary>A step is in flight or about to run.</summary>
    Running = 0,

    /// <summary>The current step asked to wait for a signal.</summary>
    Waiting = 1,

    /// <summary>A host paused the instance.</summary>
    Paused = 2,

    /// <summary>A step failed for good and its completed steps are being compensated.</summary>
    Failing = 3,

    /// <summary>A host cancelled the instance and its completed steps are being compensated.</summary>
    Cancelling = 4,

    /// <summary>Every step completed.</summary>
    Completed = 5,

    /// <summary>A step failed for good and the compensation walk finished.</summary>
    Failed = 6,

    /// <summary>A host cancelled the instance and the compensation walk finished.</summary>
    Cancelled = 7,
}
