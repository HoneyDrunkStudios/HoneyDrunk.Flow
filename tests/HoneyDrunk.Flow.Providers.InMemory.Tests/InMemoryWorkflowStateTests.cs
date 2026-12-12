using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.Contract;

namespace HoneyDrunk.Flow.Providers.InMemory.Tests;

/// <summary>The state contract against the in-memory provider, which is its reference.</summary>
public sealed class InMemoryWorkflowStateTests : WorkflowStateContract
{
    /// <inheritdoc />
    protected override IWorkflowState CreateState() => new InMemoryWorkflowState();
}
