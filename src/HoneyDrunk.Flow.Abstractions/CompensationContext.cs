using System.Globalization;
using System.Text.Json;

namespace HoneyDrunk.Flow.Abstractions;

/// <summary>What a compensation knows about the step it undoes.</summary>
/// <param name="InstanceId">The instance id.</param>
/// <param name="WorkflowName">The workflow's name.</param>
/// <param name="StepName">The completed step to undo.</param>
/// <param name="Output">The output that step recorded, or null.</param>
/// <param name="Code">The code that caused the compensation: the failure code or the cancellation reason.</param>
/// <param name="CorrelationId">The correlation identity.</param>
/// <param name="CausationId">The execution id of the completed step to undo; the compensation walk always sets it.</param>
public sealed record CompensationContext(string InstanceId, string WorkflowName, string StepName, JsonElement? Output, string Code, string CorrelationId, string? CausationId)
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

    /// <summary>Gets the checked output, a copy of the value given.</summary>
    public JsonElement? Output
    {
        get;
        init => field = FlowValidation.Payload(value, nameof(this.Output));
    } = FlowValidation.Payload(Output, nameof(Output));

    /// <summary>Gets the checked code.</summary>
    public string Code
    {
        get;
        init => field = FlowValidation.Code(value, nameof(this.Code));
    } = FlowValidation.Code(Code, nameof(Code));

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

    /// <summary>Returns ids, names and the code, and whether an output is present, never the output (ADR-0024 D10).</summary>
    /// <returns>The metadata text.</returns>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"CompensationContext {{ InstanceId = {this.InstanceId}, WorkflowName = {this.WorkflowName}, StepName = {this.StepName}, Code = {this.Code}, HasOutput = {this.Output.HasValue} }}");
}
