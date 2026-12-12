using System.Globalization;
using System.Text.Json;

namespace HoneyDrunk.Flow.Abstractions;

/// <summary>What a host gives the engine to start an instance.</summary>
/// <param name="InstanceId">
/// The host's id for the instance: 1 to 128 characters of <c>a-z</c>, <c>0-9</c>, <c>.</c>, <c>_</c>,
/// <c>:</c> or <c>-</c>, starting with <c>a-z</c> or <c>0-9</c>.
/// </param>
/// <param name="Input">The workflow's input: a JSON object of at most 4,000 characters, or null. The record keeps a copy.</param>
/// <param name="CorrelationId">The correlation identity: 1 to 128 characters with no control character.</param>
/// <param name="CausationId">What caused the start: 1 to 128 characters with no control character, or null.</param>
public sealed record WorkflowStart(string InstanceId, JsonElement? Input, string CorrelationId, string? CausationId = null)
{
    /// <summary>Gets the checked instance id.</summary>
    public string InstanceId
    {
        get;
        init => field = FlowValidation.InstanceId(value, nameof(this.InstanceId));
    } = FlowValidation.InstanceId(InstanceId, nameof(InstanceId));

    /// <summary>Gets the checked input, a copy of the value given.</summary>
    public JsonElement? Input
    {
        get;
        init => field = FlowValidation.Payload(value, nameof(this.Input));
    } = FlowValidation.Payload(Input, nameof(Input));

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

    /// <summary>Returns the instance id and whether an input is present, never the input (ADR-0024 D10).</summary>
    /// <returns>The metadata text.</returns>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"WorkflowStart {{ InstanceId = {this.InstanceId}, HasInput = {this.Input.HasValue} }}");
}
