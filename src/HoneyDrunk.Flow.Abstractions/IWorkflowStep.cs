namespace HoneyDrunk.Flow.Abstractions;

/// <summary>One step of a workflow definition.</summary>
public interface IWorkflowStep
{
    /// <summary>Gets the step's name, unique inside its workflow, from the same alphabet as a workflow name.</summary>
    string Name { get; }

    /// <summary>Gets how often the engine runs the step inside one call, and how long it waits between runs.</summary>
    StepRetry Retry { get; }

    /// <summary>Gets the compensation that undoes this step, or null when the step needs none.</summary>
    ICompensation? Compensation { get; }

    /// <summary>Runs the step.</summary>
    /// <param name="context">What the step needs to know about the instance, its earlier outputs and the signal that resumed it.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The step's result: completed, waiting for a signal, or failed.</returns>
    Task<StepResult> ExecuteAsync(StepContext context, CancellationToken cancellationToken);
}
