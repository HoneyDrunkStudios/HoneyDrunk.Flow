using System.Globalization;
using System.Text.Json;

namespace HoneyDrunk.Flow.Abstractions;

/// <summary>One completed step of an instance, as the state keeps it.</summary>
/// <param name="Name">The step's name.</param>
/// <param name="ExecutionId">The id of the execution that completed: 32 lower-case hexadecimal digits.</param>
/// <param name="Output">The step's output: a JSON object of at most 4,000 characters, or null. The record keeps a copy.</param>
/// <param name="CompletedAt">When the step completed.</param>
/// <param name="CompensatedAt">When the step was compensated, or null while it has not been.</param>
public sealed record StepRecord(string Name, string ExecutionId, JsonElement? Output, DateTimeOffset CompletedAt, DateTimeOffset? CompensatedAt)
{
    /// <summary>Gets the checked step name.</summary>
    public string Name
    {
        get;
        init => field = FlowValidation.Name(value, nameof(this.Name));
    } = FlowValidation.Name(Name, nameof(Name));

    /// <summary>Gets the checked execution id.</summary>
    public string ExecutionId
    {
        get;
        init => field = FlowValidation.ExecutionId(value, nameof(this.ExecutionId));
    } = FlowValidation.ExecutionId(ExecutionId, nameof(ExecutionId));

    /// <summary>Gets the checked output, a copy of the value given.</summary>
    public JsonElement? Output
    {
        get;
        init => field = FlowValidation.Payload(value, nameof(this.Output));
    } = FlowValidation.Payload(Output, nameof(Output));

    /// <summary>Returns the name, the execution id and whether an output is present, never the output (ADR-0024 D10).</summary>
    /// <returns>The metadata text.</returns>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"StepRecord {{ Name = {this.Name}, ExecutionId = {this.ExecutionId}, HasOutput = {this.Output.HasValue}, CompensatedAt = {this.CompensatedAt} }}");
}
