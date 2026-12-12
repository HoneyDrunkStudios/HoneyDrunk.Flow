namespace HoneyDrunk.Flow.Abstractions;

/// <summary>
/// A workflow definition: a named, versioned list of steps the engine runs in order. A host hands the
/// definition to every engine call that needs one (ADR-0024 D13).
/// </summary>
public interface IWorkflow
{
    /// <summary>Gets the workflow's name: 1 to 64 characters of <c>a-z</c>, <c>0-9</c>, <c>.</c>, <c>_</c>, <c>:</c> or <c>-</c>, starting with <c>a-z</c> or <c>0-9</c>.</summary>
    string Name { get; }

    /// <summary>Gets the definition's version, 1 or more. A stored instance runs only under the version it started under.</summary>
    int Version { get; }

    /// <summary>Gets the steps in the order they run: 1 to 32, with unique names.</summary>
    IReadOnlyList<IWorkflowStep> Steps { get; }
}
