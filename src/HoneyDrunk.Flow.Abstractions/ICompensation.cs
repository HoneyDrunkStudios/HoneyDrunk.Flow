namespace HoneyDrunk.Flow.Abstractions;

/// <summary>Undoes one completed step when a later step fails or the instance is cancelled.</summary>
public interface ICompensation
{
    /// <summary>Compensates the step. It may run more than once for one step, so it must be safe to repeat.</summary>
    /// <param name="context">The completed step, its output and the code that caused the compensation.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>A task that completes when the step is undone.</returns>
    Task CompensateAsync(CompensationContext context, CancellationToken cancellationToken);
}
