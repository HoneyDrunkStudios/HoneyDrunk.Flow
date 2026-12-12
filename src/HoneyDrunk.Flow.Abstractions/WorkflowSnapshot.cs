namespace HoneyDrunk.Flow.Abstractions;

/// <summary>Where an instance stands, as the engine reports it. It holds no input and no output.</summary>
/// <param name="InstanceId">The instance id.</param>
/// <param name="WorkflowName">The name of the definition the instance was started under.</param>
/// <param name="WorkflowVersion">The version of that definition: 1 or more.</param>
/// <param name="Status">The instance's status.</param>
/// <param name="CurrentStep">The name of the step in flight or next, or null when the instance is completed or the position is unknown.</param>
/// <param name="Code">What the instance waits for, why it was paused, cancelled or failed; null while it runs normally and when completed.</param>
/// <param name="ModifiedAt">When the instance was last saved.</param>
public sealed record WorkflowSnapshot(string InstanceId, string WorkflowName, int WorkflowVersion, WorkflowStatus Status, string? CurrentStep, string? Code, DateTimeOffset ModifiedAt)
{
    /// <summary>Gets the checked instance id.</summary>
    public string InstanceId
    {
        get;
        init => field = FlowValidation.InstanceId(value, nameof(this.InstanceId));
    } = FlowValidation.InstanceId(InstanceId, nameof(InstanceId));

    /// <summary>Gets the checked workflow name.</summary>
    public string WorkflowName
    {
        get;
        init => field = FlowValidation.Name(value, nameof(this.WorkflowName));
    } = FlowValidation.Name(WorkflowName, nameof(WorkflowName));

    /// <summary>Gets the checked workflow version.</summary>
    public int WorkflowVersion
    {
        get;
        init => field = FlowValidation.Version(value, nameof(this.WorkflowVersion));
    } = FlowValidation.Version(WorkflowVersion, nameof(WorkflowVersion));

    /// <summary>Gets the checked status.</summary>
    public WorkflowStatus Status
    {
        get;
        init => field = FlowValidation.Status(value, nameof(this.Status));
    } = FlowValidation.Status(Status, nameof(Status));

    /// <summary>Gets the checked current step name.</summary>
    public string? CurrentStep
    {
        get;
        init => field = FlowValidation.NameOrNull(value, nameof(this.CurrentStep));
    } = FlowValidation.NameOrNull(CurrentStep, nameof(CurrentStep));

    /// <summary>Gets the checked code.</summary>
    public string? Code
    {
        get;
        init => field = FlowValidation.CodeOrNull(value, nameof(this.Code));
    } = FlowValidation.CodeOrNull(Code, nameof(Code));
}
