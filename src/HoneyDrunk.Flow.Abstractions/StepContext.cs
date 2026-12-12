using System.Globalization;
using System.Text.Json;

namespace HoneyDrunk.Flow.Abstractions;

/// <summary>What a step knows about its instance when the engine runs it.</summary>
/// <param name="InstanceId">The instance id.</param>
/// <param name="WorkflowName">The workflow's name.</param>
/// <param name="StepName">The step's name.</param>
/// <param name="ExecutionId">This execution's id: a version 7 GUID as 32 lower-case hexadecimal digits, made by the engine.</param>
/// <param name="Attempt">How many times the step has been executed in this instance, this execution included: 1 or more.</param>
/// <param name="WasInterrupted">True when an earlier execution of this step started and never reported, so the step may have done its work already.</param>
/// <param name="Input">The workflow's input, or null.</param>
/// <param name="Outputs">The outputs of the steps that completed before this one, keyed by step name. The record keeps a read-only copy.</param>
/// <param name="Signal">The signal that resumed the instance, or null when the step runs without one.</param>
/// <param name="CorrelationId">The correlation identity.</param>
/// <param name="CausationId">The first step's causation id is the start's; each later step's is the execution id of the step before it.</param>
public sealed record StepContext(
    string InstanceId,
    string WorkflowName,
    string StepName,
    string ExecutionId,
    int Attempt,
    bool WasInterrupted,
    JsonElement? Input,
    IReadOnlyDictionary<string, JsonElement?> Outputs,
    WorkflowSignal? Signal,
    string CorrelationId,
    string? CausationId)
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

    /// <summary>Gets the checked step name.</summary>
    public string StepName
    {
        get;
        init => field = FlowValidation.Name(value, nameof(this.StepName));
    } = FlowValidation.Name(StepName, nameof(StepName));

    /// <summary>Gets the checked execution id.</summary>
    public string ExecutionId
    {
        get;
        init => field = FlowValidation.ExecutionId(value, nameof(this.ExecutionId));
    } = FlowValidation.ExecutionId(ExecutionId, nameof(ExecutionId));

    /// <summary>Gets the checked attempt number.</summary>
    public int Attempt
    {
        get;
        init => field = FlowValidation.Attempt(value, 1, nameof(this.Attempt));
    } = FlowValidation.Attempt(Attempt, 1, nameof(Attempt));

    /// <summary>Gets the checked input, a copy of the value given.</summary>
    public JsonElement? Input
    {
        get;
        init => field = FlowValidation.Payload(value, nameof(this.Input));
    } = FlowValidation.Payload(Input, nameof(Input));

    /// <summary>Gets the read-only copy of the earlier steps' outputs, keyed by step name.</summary>
    public IReadOnlyDictionary<string, JsonElement?> Outputs
    {
        get;
        init => field = FlowValidation.Outputs(value, nameof(this.Outputs));
    } = FlowValidation.Outputs(Outputs, nameof(Outputs));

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

    /// <summary>Returns ids, names, the attempt and counts, never an input, an output or a payload (ADR-0024 D10).</summary>
    /// <returns>The metadata text.</returns>
    public override string ToString() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"StepContext {{ InstanceId = {this.InstanceId}, WorkflowName = {this.WorkflowName}, StepName = {this.StepName}, ExecutionId = {this.ExecutionId}, Attempt = {this.Attempt}, WasInterrupted = {this.WasInterrupted}, HasInput = {this.Input.HasValue}, OutputCount = {this.Outputs.Count}, HasSignal = {this.Signal is not null} }}");
}
