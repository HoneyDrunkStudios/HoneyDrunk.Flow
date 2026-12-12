namespace HoneyDrunk.Flow.Abstractions;

/// <summary>The bounds every Flow record checks in its constructor.</summary>
public static class FlowLimits
{
    /// <summary>The longest instance id: characters of <c>a-z</c>, <c>0-9</c>, <c>.</c>, <c>_</c>, <c>:</c> or <c>-</c>, starting with <c>a-z</c> or <c>0-9</c>.</summary>
    public const int MaxInstanceIdLength = 128;

    /// <summary>The longest workflow, step or signal name, from the same alphabet as an instance id.</summary>
    public const int MaxNameLength = 64;

    /// <summary>The longest code: characters of <c>a-z</c>, <c>0-9</c> or <c>_</c>.</summary>
    public const int MaxCodeLength = 64;

    /// <summary>The most steps a definition may hold, and the highest step position an instance records.</summary>
    public const int MaxSteps = 32;

    /// <summary>The longest input, step output or signal payload, in characters of serialized JSON. Each is a JSON object.</summary>
    public const int MaxPayloadLength = 4_000;

    /// <summary>The longest correlation or causation id, in characters.</summary>
    public const int MaxIdentityLength = 128;

    /// <summary>The most executions of one step inside one engine call.</summary>
    public const int MaxRetryAttempts = 10;

    /// <summary>The length of an execution id: a version 7 GUID as lower-case hexadecimal digits.</summary>
    public const int ExecutionIdLength = 32;

    /// <summary>The longest delay between two executions of a step.</summary>
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(5);
}
