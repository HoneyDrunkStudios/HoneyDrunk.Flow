using System.Globalization;
using System.Text.Json;

namespace HoneyDrunk.Flow.Abstractions;

/// <summary>What a host sends to resume an instance.</summary>
/// <param name="Name">The signal's name: 1 to 64 characters of <c>a-z</c>, <c>0-9</c>, <c>.</c>, <c>_</c>, <c>:</c> or <c>-</c>, starting with <c>a-z</c> or <c>0-9</c>.</param>
/// <param name="Payload">The signal's payload: a JSON object of at most 4,000 characters, or null. The record keeps a copy.</param>
public sealed record WorkflowSignal(string Name, JsonElement? Payload = null)
{
    /// <summary>Gets the checked name.</summary>
    public string Name
    {
        get;
        init => field = FlowValidation.Name(value, nameof(this.Name));
    } = FlowValidation.Name(Name, nameof(Name));

    /// <summary>Gets the checked payload, a copy of the value given.</summary>
    public JsonElement? Payload
    {
        get;
        init => field = FlowValidation.Payload(value, nameof(this.Payload));
    } = FlowValidation.Payload(Payload, nameof(Payload));

    /// <summary>Returns the name and whether a payload is present, never the payload (ADR-0024 D10).</summary>
    /// <returns>The metadata text.</returns>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"WorkflowSignal {{ Name = {this.Name}, HasPayload = {this.Payload.HasValue} }}");
}
