namespace HoneyDrunk.Flow.Abstractions;

/// <summary>
/// Runs workflow definitions: starts, resumes, pauses, cancels and compensates instances, and reports
/// where they stand. A host makes one call per instance at a time (ADR-0024 D14), pause and cancel included: the engine
/// cannot tell a dead call from a live one, so a resume, pause or cancel on a running instance takes it over, and the
/// call that saved last wins while the other throws <see cref="WorkflowConflictException"/> at its next save.
/// </summary>
public interface IWorkflowEngine
{
    /// <summary>Starts an instance and runs its steps until it completes, waits, fails or is cancelled by the caller.</summary>
    /// <param name="workflow">The definition to run.</param>
    /// <param name="start">The instance id, input and identities.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The instance's standing. A start for an id that exists returns that instance's standing and runs nothing.</returns>
    Task<WorkflowSnapshot> StartAsync(IWorkflow workflow, WorkflowStart start, CancellationToken cancellationToken = default);

    /// <summary>Resumes a waiting, paused or interrupted instance with a signal.</summary>
    /// <param name="workflow">The definition the instance runs under.</param>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="signal">The signal the current step receives.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The instance's standing after the run.</returns>
    Task<WorkflowSnapshot> ResumeAsync(IWorkflow workflow, string instanceId, WorkflowSignal signal, CancellationToken cancellationToken = default);

    /// <summary>Pauses a running or waiting instance.</summary>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="reasonCode">The code that says why: 1 to 64 characters of <c>a-z</c>, <c>0-9</c> or <c>_</c>.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The instance's standing.</returns>
    Task<WorkflowSnapshot> PauseAsync(string instanceId, string reasonCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels an instance and compensates its completed steps in reverse order. On an instance that is already cancelling
    /// it continues the walk and keeps the reason code stored by the first cancel. The step in flight when the instance
    /// is cancelled has no record and is not compensated: resume it first if its work must be undone, or have the step
    /// undo its own partial work.
    /// </summary>
    /// <param name="workflow">The definition the instance runs under.</param>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="reasonCode">The code that says why: 1 to 64 characters of <c>a-z</c>, <c>0-9</c> or <c>_</c>.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The instance's standing after the walk.</returns>
    Task<WorkflowSnapshot> CancelAsync(IWorkflow workflow, string instanceId, string reasonCode, CancellationToken cancellationToken = default);

    /// <summary>Continues a compensation walk that stopped because a compensation threw.</summary>
    /// <param name="workflow">The definition the instance runs under.</param>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The instance's standing after the walk.</returns>
    Task<WorkflowSnapshot> CompensateAsync(IWorkflow workflow, string instanceId, CancellationToken cancellationToken = default);

    /// <summary>Reads where an instance stands.</summary>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>The instance's standing, or null when no instance has the id.</returns>
    Task<WorkflowSnapshot?> GetStatusAsync(string instanceId, CancellationToken cancellationToken = default);
}
