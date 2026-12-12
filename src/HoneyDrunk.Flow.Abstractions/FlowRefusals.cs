namespace HoneyDrunk.Flow.Abstractions;

/// <summary>The codes a <see cref="WorkflowRefusedException"/> carries.</summary>
public static class FlowRefusals
{
    /// <summary>No instance exists with the id.</summary>
    public const string UnknownInstance = "unknown_instance";

    /// <summary>The stored instance was started under another workflow name or version, or its position is past the definition's steps.</summary>
    public const string DefinitionMismatch = "definition_mismatch";

    /// <summary>The definition breaks the limits: its name, version, step count or step names.</summary>
    public const string InvalidDefinition = "invalid_definition";

    /// <summary>The instance is failing or cancelling and cannot be resumed.</summary>
    public const string NotResumable = "not_resumable";

    /// <summary>The instance is failing or cancelling and cannot be paused.</summary>
    public const string NotPausable = "not_pausable";
}
