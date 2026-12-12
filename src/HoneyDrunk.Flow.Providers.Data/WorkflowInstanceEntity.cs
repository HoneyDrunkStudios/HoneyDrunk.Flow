namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>One row of <c>flow.WorkflowInstance</c>: one run of one workflow definition, with where it stands.</summary>
internal sealed class WorkflowInstanceEntity
{
    /// <summary>Gets or sets the host's instance id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the definition the instance was started under.</summary>
    public string WorkflowName { get; set; } = string.Empty;

    /// <summary>Gets or sets the version of that definition.</summary>
    public int WorkflowVersion { get; set; }

    /// <summary>Gets or sets the status, as one of eight lower-case words.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets the zero-based index of the step in flight or next.</summary>
    public int CurrentStep { get; set; }

    /// <summary>Gets or sets the name of that step; null exactly when the instance is completed.</summary>
    public string? CurrentStepName { get; set; }

    /// <summary>Gets or sets how many times the current step has been executed.</summary>
    public int Attempt { get; set; }

    /// <summary>Gets or sets a value indicating whether the current step started and has not reported.</summary>
    public bool IsStepInFlight { get; set; }

    /// <summary>Gets or sets what the instance waits for, or why it was paused, cancelled or failed.</summary>
    public string? Code { get; set; }

    /// <summary>Gets or sets the start's input as JSON object text, or null.</summary>
    public string? InputJson { get; set; }

    /// <summary>Gets or sets the completed steps as a JSON array.</summary>
    public string StepsJson { get; set; } = "[]";

    /// <summary>Gets or sets the start's correlation identity.</summary>
    public string CorrelationId { get; set; } = string.Empty;

    /// <summary>Gets or sets the start's causation id, or null.</summary>
    public string? CausationId { get; set; }

    /// <summary>Gets or sets the creation instant, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets the instant of the last save, in UTC.</summary>
    public DateTimeOffset ModifiedAt { get; set; }

    /// <summary>Gets or sets the revision: 1 on create and plus 1 on every save.</summary>
    public long Revision { get; set; }
}
