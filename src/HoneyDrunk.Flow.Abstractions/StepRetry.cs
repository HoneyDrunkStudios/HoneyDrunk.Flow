namespace HoneyDrunk.Flow.Abstractions;

/// <summary>How often the engine runs a step inside one call, and how long it waits between runs.</summary>
/// <param name="MaxAttempts">The most executions of the step inside one engine call: 1 to 10.</param>
/// <param name="Delay">The wait between two executions: 0 to 5 minutes.</param>
public sealed record StepRetry(int MaxAttempts, TimeSpan Delay)
{
    /// <summary>Gets a retry of one execution and no delay.</summary>
    public static StepRetry None { get; } = new(1, TimeSpan.Zero);

    /// <summary>Gets the checked attempt bound.</summary>
    public int MaxAttempts
    {
        get;
        init => field = FlowValidation.RetryAttempts(value, nameof(this.MaxAttempts));
    } = FlowValidation.RetryAttempts(MaxAttempts, nameof(MaxAttempts));

    /// <summary>Gets the checked delay.</summary>
    public TimeSpan Delay
    {
        get;
        init => field = FlowValidation.RetryDelay(value, nameof(this.Delay));
    } = FlowValidation.RetryDelay(Delay, nameof(Delay));
}
