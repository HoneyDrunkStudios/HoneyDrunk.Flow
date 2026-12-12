using System.Globalization;
using System.Text.Json;

namespace HoneyDrunk.Flow.Abstractions;

/// <summary>What a step reports when it returns.</summary>
/// <param name="Outcome">Whether the step completed, waits for a signal or failed.</param>
/// <param name="Output">A completed step's output: a JSON object of at most 4,000 characters, or null. A waiting or failed result carries none.</param>
/// <param name="Code">The code a waiting or failed result carries: 1 to 64 characters of <c>a-z</c>, <c>0-9</c> or <c>_</c>. A completed result carries none.</param>
public sealed record StepResult(StepOutcome Outcome, JsonElement? Output, string? Code)
{
    /// <summary>Gets the checked outcome.</summary>
    public StepOutcome Outcome { get; } = Enum.IsDefined(Outcome)
        ? Outcome
        : throw new ArgumentOutOfRangeException(nameof(Outcome), "An outcome must be a defined step outcome.");

    /// <summary>Gets the checked output, a copy of the value given.</summary>
    public JsonElement? Output { get; } = FlowValidation.StepOutput(Outcome, Output, nameof(Output));

    /// <summary>Gets the checked code.</summary>
    public string? Code { get; } = FlowValidation.StepCode(Outcome, Code, nameof(Code));

    /// <summary>Creates a completed result.</summary>
    /// <param name="output">The step's output, or null.</param>
    /// <returns>A completed result with no code.</returns>
    public static StepResult Completed(JsonElement? output = null) => new(StepOutcome.Completed, output, null);

    /// <summary>Creates a result that rests the instance until a host signals it.</summary>
    /// <param name="code">What the step waits for.</param>
    /// <returns>A waiting result with the code and no output.</returns>
    public static StepResult Waiting(string code) => new(StepOutcome.Waiting, null, code);

    /// <summary>Creates a failed result.</summary>
    /// <param name="code">Why the step failed.</param>
    /// <returns>A failed result with the code and no output.</returns>
    public static StepResult Failed(string code) => new(StepOutcome.Failed, null, code);

    /// <summary>Returns the outcome, the code and whether an output is present, never the output (ADR-0024 D10).</summary>
    /// <returns>The metadata text.</returns>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"StepResult {{ Outcome = {this.Outcome}, Code = {this.Code}, HasOutput = {this.Output.HasValue} }}");
}
