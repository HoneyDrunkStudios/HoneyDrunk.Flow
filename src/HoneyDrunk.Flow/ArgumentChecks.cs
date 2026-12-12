using System.Text.RegularExpressions;

namespace HoneyDrunk.Flow;

/// <summary>
/// The runtime's one home for the patterns it checks: the instance id, the name and the code of the pinned
/// limits. A refusal names the parameter and states the rule; it never echoes the value, which may be anything a
/// host passed (ADR-0024 D10).
/// </summary>
internal static partial class ArgumentChecks
{
    /// <summary>Tells whether a string is a name: 1 to 64 characters of a-z, 0-9, '.', '_', ':' or '-', starting with a-z or 0-9.</summary>
    /// <param name="name">The string.</param>
    /// <returns>Whether it is a name.</returns>
    public static bool IsName(string? name) => name is not null && NamePattern().IsMatch(name);

    /// <summary>Tells whether a string is an instance id: 1 to 128 characters of a-z, 0-9, '.', '_', ':' or '-', starting with a-z or 0-9.</summary>
    /// <param name="instanceId">The string.</param>
    /// <returns>Whether it is an instance id.</returns>
    public static bool IsInstanceId(string? instanceId) => instanceId is not null && InstanceIdPattern().IsMatch(instanceId);

    /// <summary>Checks an instance id: 1 to 128 characters of a-z, 0-9, '.', '_', ':' or '-', starting with a-z or 0-9.</summary>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The instance id, unchanged.</returns>
    /// <exception cref="ArgumentNullException">The instance id is null.</exception>
    /// <exception cref="ArgumentException">The instance id breaks the rule.</exception>
    public static string InstanceId(string instanceId, string paramName)
    {
        ArgumentNullException.ThrowIfNull(instanceId, paramName);
        return InstanceIdPattern().IsMatch(instanceId)
            ? instanceId
            : throw new ArgumentException("An instance id must be 1 to 128 characters of a-z, 0-9, '.', '_', ':' or '-', starting with a-z or 0-9.", paramName);
    }

    /// <summary>Checks a reason code: 1 to 64 characters of a-z, 0-9 or '_'.</summary>
    /// <param name="code">The code.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The code, unchanged.</returns>
    /// <exception cref="ArgumentNullException">The code is null.</exception>
    /// <exception cref="ArgumentException">The code breaks the rule.</exception>
    public static string ReasonCode(string code, string paramName)
    {
        ArgumentNullException.ThrowIfNull(code, paramName);
        return CodePattern().IsMatch(code)
            ? code
            : throw new ArgumentException("A reason code must be 1 to 64 characters of a-z, 0-9 or '_'.", paramName);
    }

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9._:-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9._:-]{0,127}\z", RegexOptions.CultureInvariant)]
    private static partial Regex InstanceIdPattern();

    [GeneratedRegex(@"\A[a-z0-9_]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
