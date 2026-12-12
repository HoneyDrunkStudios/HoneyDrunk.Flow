namespace HoneyDrunk.Flow.Abstractions;

/// <summary>What a step reports when it returns. The numbers are part of the frozen shape.</summary>
public enum StepOutcome
{
    /// <summary>The step finished; the workflow moves to the next step.</summary>
    Completed = 0,

    /// <summary>The step asks to rest until a host signals the instance.</summary>
    Waiting = 1,

    /// <summary>The step failed; the engine retries it or compensates.</summary>
    Failed = 2,
}
