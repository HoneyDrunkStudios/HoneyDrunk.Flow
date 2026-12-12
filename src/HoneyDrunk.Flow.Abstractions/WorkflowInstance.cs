using System.Globalization;
using System.Text.Json;

namespace HoneyDrunk.Flow.Abstractions;

/// <summary>
/// One run of one workflow definition, with everything the engine needs to continue it: the position,
/// the completed steps and their outputs, and the identities (ADR-0024 D3). A state provider stores it.
/// </summary>
/// <param name="InstanceId">The instance id.</param>
/// <param name="WorkflowName">The name of the definition the instance was started under.</param>
/// <param name="WorkflowVersion">The version of that definition: 1 or more.</param>
/// <param name="Status">The instance's status.</param>
/// <param name="CurrentStep">The zero-based position of the step in flight or next: 0 to 32. It equals the step count when the instance is completed.</param>
/// <param name="CurrentStepName">The name of the definition's step at <paramref name="CurrentStep"/> when the instance was last saved; null exactly when <paramref name="Status"/> is <see cref="WorkflowStatus.Completed"/>. It lets a caller that holds no definition name the step, and lets the engine see a renamed step.</param>
/// <param name="Attempt">How many times the current step has been executed: 0 or more.</param>
/// <param name="IsStepInFlight">True when the current step started and has not reported.</param>
/// <param name="Code">What the instance waits for, why it was paused, cancelled or failed; null while it runs normally and when completed.</param>
/// <param name="Input">The start's input, or null. The record keeps a copy.</param>
/// <param name="Steps">The completed steps in order: at most 32. The record keeps a read-only copy.</param>
/// <param name="CorrelationId">The start's correlation identity.</param>
/// <param name="CausationId">The start's causation id, or null when the start named none.</param>
/// <param name="CreatedAt">When the instance was created.</param>
/// <param name="ModifiedAt">When the instance was last saved.</param>
/// <param name="Revision">1 on create and plus 1 on every save: 1 or more. It is the compare-and-set.</param>
public sealed record WorkflowInstance(
    string InstanceId,
    string WorkflowName,
    int WorkflowVersion,
    WorkflowStatus Status,
    int CurrentStep,
    string? CurrentStepName,
    int Attempt,
    bool IsStepInFlight,
    string? Code,
    JsonElement? Input,
    IReadOnlyList<StepRecord> Steps,
    string CorrelationId,
    string? CausationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset ModifiedAt,
    long Revision)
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

    /// <summary>Gets the checked step position.</summary>
    public int CurrentStep
    {
        get;
        init => field = FlowValidation.Position(value, nameof(this.CurrentStep));
    } = FlowValidation.Position(CurrentStep, nameof(CurrentStep));

    /// <summary>Gets the checked name of the current step: null exactly when the status is completed.</summary>
    public string? CurrentStepName
    {
        get;
        init => field = FlowValidation.NameOrNull(value, nameof(this.CurrentStepName));
    } = FlowValidation.CurrentStepName(CurrentStepName, Status, nameof(CurrentStepName));

    /// <summary>Gets the checked attempt count.</summary>
    public int Attempt
    {
        get;
        init => field = FlowValidation.Attempt(value, 0, nameof(this.Attempt));
    } = FlowValidation.Attempt(Attempt, 0, nameof(Attempt));

    /// <summary>Gets the checked code.</summary>
    public string? Code
    {
        get;
        init => field = FlowValidation.CodeOrNull(value, nameof(this.Code));
    } = FlowValidation.CodeOrNull(Code, nameof(Code));

    /// <summary>Gets the checked input, a copy of the value given.</summary>
    public JsonElement? Input
    {
        get;
        init => field = FlowValidation.Payload(value, nameof(this.Input));
    } = FlowValidation.Payload(Input, nameof(Input));

    /// <summary>Gets the read-only copy of the completed steps.</summary>
    public IReadOnlyList<StepRecord> Steps
    {
        get;
        init => field = FlowValidation.Steps(value, nameof(this.Steps));
    } = FlowValidation.Steps(Steps, nameof(Steps));

    /// <summary>Gets the checked correlation id.</summary>
    public string CorrelationId
    {
        get;
        init => field = FlowValidation.Identity(value, nameof(this.CorrelationId));
    } = FlowValidation.Identity(CorrelationId, nameof(CorrelationId));

    /// <summary>Gets the checked causation id.</summary>
    public string? CausationId
    {
        get;
        init => field = FlowValidation.IdentityOrNull(value, nameof(this.CausationId));
    } = FlowValidation.IdentityOrNull(CausationId, nameof(CausationId));

    /// <summary>Gets the checked revision.</summary>
    public long Revision
    {
        get;
        init => field = FlowValidation.Revision(value, nameof(this.Revision));
    } = FlowValidation.Revision(Revision, nameof(Revision));

    /// <summary>Returns ids, names, the position, the status and counts, never an input or an output (ADR-0024 D10).</summary>
    /// <returns>The metadata text.</returns>
    public override string ToString() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"WorkflowInstance {{ InstanceId = {this.InstanceId}, WorkflowName = {this.WorkflowName}, WorkflowVersion = {this.WorkflowVersion}, Status = {this.Status}, CurrentStep = {this.CurrentStep}, CurrentStepName = {this.CurrentStepName}, Attempt = {this.Attempt}, IsStepInFlight = {this.IsStepInFlight}, Code = {this.Code}, HasInput = {this.Input.HasValue}, CompletedSteps = {this.Steps.Count}, Revision = {this.Revision} }}");
}
