using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HoneyDrunk.Flow.Abstractions;

/// <summary>
/// The checks the Flow records make. Every refusal names the parameter and states the rule; none
/// echoes the refused value, which may be an id or a payload (ADR-0024 D10).
/// </summary>
internal static partial class FlowValidation
{
    /// <summary>Checks an instance id against <c>^[a-z0-9][a-z0-9._:-]{0,127}$</c>.</summary>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The instance id, unchanged.</returns>
    internal static string InstanceId(string instanceId, string paramName)
    {
        ArgumentNullException.ThrowIfNull(instanceId, paramName);
        return InstanceIdPattern().IsMatch(instanceId)
            ? instanceId
            : throw new ArgumentException("An instance id must be 1 to 128 characters of a-z, 0-9, '.', '_', ':' or '-', starting with a-z or 0-9.", paramName);
    }

    /// <summary>Checks a workflow, step or signal name against <c>^[a-z0-9][a-z0-9._:-]{0,63}$</c>.</summary>
    /// <param name="name">The name.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The name, unchanged.</returns>
    internal static string Name(string name, string paramName)
    {
        ArgumentNullException.ThrowIfNull(name, paramName);
        return NamePattern().IsMatch(name)
            ? name
            : throw new ArgumentException("A name must be 1 to 64 characters of a-z, 0-9, '.', '_', ':' or '-', starting with a-z or 0-9.", paramName);
    }

    /// <summary>Checks an optional name.</summary>
    /// <param name="name">The name, or null.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The name, unchanged.</returns>
    internal static string? NameOrNull(string? name, string paramName) => name is null ? null : Name(name, paramName);

    /// <summary>Checks the name of an instance's current step against its status: a name for every status but completed, none for completed.</summary>
    /// <param name="name">The name, or null.</param>
    /// <param name="status">The instance's status.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The name, unchanged.</returns>
    internal static string? CurrentStepName(string? name, WorkflowStatus status, string paramName)
    {
        var isCompleted = status == WorkflowStatus.Completed;
        if (isCompleted != (name is null))
        {
            throw new ArgumentException("The current step's name is null exactly when the status is completed.", paramName);
        }

        return NameOrNull(name, paramName);
    }

    /// <summary>Checks a code against <c>^[a-z0-9_]{1,64}$</c>.</summary>
    /// <param name="code">The code.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The code, unchanged.</returns>
    internal static string Code(string code, string paramName)
    {
        ArgumentNullException.ThrowIfNull(code, paramName);
        return CodePattern().IsMatch(code)
            ? code
            : throw new ArgumentException("A code must be 1 to 64 characters of a-z, 0-9 or '_'.", paramName);
    }

    /// <summary>Checks an optional code.</summary>
    /// <param name="code">The code, or null.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The code, unchanged.</returns>
    internal static string? CodeOrNull(string? code, string paramName) => code is null ? null : Code(code, paramName);

    /// <summary>Checks a correlation or causation id: 1 to 128 characters with no control character.</summary>
    /// <param name="identity">The id.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The id, unchanged.</returns>
    internal static string Identity(string identity, string paramName)
    {
        ArgumentNullException.ThrowIfNull(identity, paramName);
        return identity.Length is >= 1 and <= FlowLimits.MaxIdentityLength && !identity.Any(char.IsControl)
            ? identity
            : throw new ArgumentException("An identity must be 1 to 128 characters with no control character.", paramName);
    }

    /// <summary>Checks an optional correlation or causation id.</summary>
    /// <param name="identity">The id, or null.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The id, unchanged.</returns>
    internal static string? IdentityOrNull(string? identity, string paramName) => identity is null ? null : Identity(identity, paramName);

    /// <summary>Checks an execution id: 32 lower-case hexadecimal digits.</summary>
    /// <param name="executionId">The execution id.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The execution id, unchanged.</returns>
    internal static string ExecutionId(string executionId, string paramName)
    {
        ArgumentNullException.ThrowIfNull(executionId, paramName);
        return ExecutionIdPattern().IsMatch(executionId)
            ? executionId
            : throw new ArgumentException("An execution id must be 32 lower-case hexadecimal digits.", paramName);
    }

    /// <summary>Copies an optional payload and checks that it is a JSON object holding at most 4,000 characters when serialized.</summary>
    /// <param name="value">The value, or null.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>A copy of the value that no longer depends on its source document, or null.</returns>
    internal static JsonElement? Payload(JsonElement? value, string paramName)
    {
        if (value is not { } element)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("A payload must be a JSON object.", paramName);
        }

        var copy = element.Clone();
        var raw = copy.GetRawText();
        if (raw.Length > FlowLimits.MaxPayloadLength)
        {
            throw new ArgumentException("A payload must hold at most 4,000 characters when serialized.", paramName);
        }

        if (NestsAtMost(raw, FlowLimits.MaxPayloadDepth))
        {
            return copy;
        }

        // A strict reader refuses too-deep text and also lenient text (a trailing comma or a comment kept by a
        // lenient parse); with no depth limit in the way, only the second still fails.
        throw new ArgumentException(
            NestsAtMost(raw, raw.Length)
                ? "A payload must nest at most 32 levels deep."
                : "A payload must be strict JSON: no comments and no trailing commas.",
            paramName);
    }

    /// <summary>Checks a step result's output against its outcome: only a completed result carries one.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <param name="output">The output, or null.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>A copy of the output, or null.</returns>
    internal static JsonElement? StepOutput(StepOutcome outcome, JsonElement? output, string paramName) =>
        output.HasValue && outcome != StepOutcome.Completed
            ? throw new ArgumentException("Only a completed result carries an output.", paramName)
            : Payload(output, paramName);

    /// <summary>Checks a step result's code against its outcome: a completed result has none; a waiting or failed result needs one.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <param name="code">The code, or null.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The code, unchanged.</returns>
    internal static string? StepCode(StepOutcome outcome, string? code, string paramName)
    {
        if (outcome == StepOutcome.Completed)
        {
            return code is null ? null : throw new ArgumentException("A completed result carries no code.", paramName);
        }

        return code is null ? throw new ArgumentException("A waiting or failed result needs a code.", paramName) : Code(code, paramName);
    }

    /// <summary>Checks a retry's attempt bound: 1 to 10.</summary>
    /// <param name="maxAttempts">The bound.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The bound, unchanged.</returns>
    internal static int RetryAttempts(int maxAttempts, string paramName) =>
        maxAttempts is >= 1 and <= FlowLimits.MaxRetryAttempts
            ? maxAttempts
            : throw new ArgumentOutOfRangeException(paramName, "A step runs 1 to 10 times inside one engine call.");

    /// <summary>Checks a retry's delay: 0 to 5 minutes.</summary>
    /// <param name="delay">The delay.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The delay, unchanged.</returns>
    internal static TimeSpan RetryDelay(TimeSpan delay, string paramName) =>
        delay >= TimeSpan.Zero && delay <= FlowLimits.MaxRetryDelay
            ? delay
            : throw new ArgumentOutOfRangeException(paramName, "A retry delay is 0 to 5 minutes.");

    /// <summary>Checks that a status is one the enum defines.</summary>
    /// <param name="status">The status.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The status, unchanged.</returns>
    internal static WorkflowStatus Status(WorkflowStatus status, string paramName) =>
        Enum.IsDefined(status) ? status : throw new ArgumentOutOfRangeException(paramName, "A status must be a defined workflow status.");

    /// <summary>Checks that a workflow version is 1 or more.</summary>
    /// <param name="version">The version.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The version, unchanged.</returns>
    internal static int Version(int version, string paramName) =>
        version >= 1 ? version : throw new ArgumentOutOfRangeException(paramName, "A workflow version must be 1 or more.");

    /// <summary>Checks that a step position is 0 to 32.</summary>
    /// <param name="position">The position.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The position, unchanged.</returns>
    internal static int Position(int position, string paramName) =>
        position is >= 0 and <= FlowLimits.MaxSteps ? position : throw new ArgumentOutOfRangeException(paramName, "A step position must be 0 to 32.");

    /// <summary>Checks that an attempt count is at least a minimum.</summary>
    /// <param name="attempt">The attempt count.</param>
    /// <param name="minimum">The least accepted value.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The attempt count, unchanged.</returns>
    internal static int Attempt(int attempt, int minimum, string paramName) =>
        attempt >= minimum ? attempt : throw new ArgumentOutOfRangeException(paramName, "An attempt count is below its least value.");

    /// <summary>Checks that a revision is 1 or more.</summary>
    /// <param name="revision">The revision.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The revision, unchanged.</returns>
    internal static long Revision(long revision, string paramName) =>
        revision >= 1 ? revision : throw new ArgumentOutOfRangeException(paramName, "A revision must be 1 or more.");

    /// <summary>Copies the completed steps of an instance into a read-only list of at most 32 records.</summary>
    /// <param name="steps">The records.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>A read-only copy.</returns>
    internal static IReadOnlyList<StepRecord> Steps(IReadOnlyList<StepRecord> steps, string paramName)
    {
        ArgumentNullException.ThrowIfNull(steps, paramName);
        if (steps.Count > FlowLimits.MaxSteps)
        {
            throw new ArgumentException("An instance holds at most 32 completed steps.", paramName);
        }

        var copy = steps.ToArray();
        return copy.Any(step => step is null)
            ? throw new ArgumentException("A completed step must not be null.", paramName)
            : Array.AsReadOnly(copy);
    }

    /// <summary>Copies the outputs of earlier steps, keyed by step name, into a read-only dictionary.</summary>
    /// <param name="outputs">The outputs.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>A read-only copy whose values no longer depend on their source documents.</returns>
    internal static IReadOnlyDictionary<string, JsonElement?> Outputs(IReadOnlyDictionary<string, JsonElement?> outputs, string paramName)
    {
        ArgumentNullException.ThrowIfNull(outputs, paramName);
        if (outputs.Count > FlowLimits.MaxSteps)
        {
            throw new ArgumentException("A step sees at most 32 outputs.", paramName);
        }

        var copy = new Dictionary<string, JsonElement?>(outputs.Count, StringComparer.Ordinal);
        foreach (var pair in outputs)
        {
            copy.Add(Name(pair.Key, paramName), Payload(pair.Value, paramName));
        }

        return new ReadOnlyDictionary<string, JsonElement?>(copy);
    }

    /// <summary>
    /// Tells whether JSON text nests at most a number of levels. A reader whose depth limit is that number does the
    /// counting, so a payload parsed under a raised limit (thousands of levels in 4,000 characters) is refused
    /// without recursion.
    /// </summary>
    private static bool NestsAtMost(string json, int maxDepth)
    {
        var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(json), new JsonReaderOptions { MaxDepth = maxDepth });
        try
        {
            var tokens = 0;
            while (reader.Read())
            {
                tokens++;
            }

            return tokens > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9._:-]{0,127}\z", RegexOptions.CultureInvariant)]
    private static partial Regex InstanceIdPattern();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9._:-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"\A[a-z0-9_]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    [GeneratedRegex(@"\A[0-9a-f]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExecutionIdPattern();
}
