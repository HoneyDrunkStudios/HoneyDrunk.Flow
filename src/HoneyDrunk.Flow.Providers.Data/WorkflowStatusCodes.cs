using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>
/// The stored words of <see cref="WorkflowStatus"/>, written and read through explicit switches so that renaming or
/// reordering the enum can never change stored data.
/// </summary>
internal static class WorkflowStatusCodes
{
    /// <summary>Returns the lower-case word stored for a status.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The word.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined status.</exception>
    internal static string ToCode(WorkflowStatus status) => status switch
    {
        WorkflowStatus.Running => "running",
        WorkflowStatus.Waiting => "waiting",
        WorkflowStatus.Paused => "paused",
        WorkflowStatus.Failing => "failing",
        WorkflowStatus.Cancelling => "cancelling",
        WorkflowStatus.Completed => "completed",
        WorkflowStatus.Failed => "failed",
        WorkflowStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(status), "The status is not a defined workflow status."),
    };

    /// <summary>Returns the status a stored word stands for.</summary>
    /// <param name="code">The stored word.</param>
    /// <returns>The status.</returns>
    /// <exception cref="InvalidOperationException">The word is not one of the eight; the message names the column, not the value.</exception>
    internal static WorkflowStatus FromCode(string code) => code switch
    {
        "running" => WorkflowStatus.Running,
        "waiting" => WorkflowStatus.Waiting,
        "paused" => WorkflowStatus.Paused,
        "failing" => WorkflowStatus.Failing,
        "cancelling" => WorkflowStatus.Cancelling,
        "completed" => WorkflowStatus.Completed,
        "failed" => WorkflowStatus.Failed,
        "cancelled" => WorkflowStatus.Cancelled,
        _ => throw new InvalidOperationException("The stored Status column of a workflow instance holds a word that is not a workflow status."),
    };
}
