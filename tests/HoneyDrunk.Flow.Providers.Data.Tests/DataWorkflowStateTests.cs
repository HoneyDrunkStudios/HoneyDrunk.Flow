using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.Contract;

namespace HoneyDrunk.Flow.Providers.Data.Tests;

/// <summary>The state contract against the Data provider on SQLite.</summary>
public sealed class DataWorkflowStateTests : WorkflowStateContract, IDisposable
{
    private readonly SqliteDatabase database = new();

    /// <inheritdoc />
    public void Dispose() => this.database.Dispose();

    /// <inheritdoc />
    protected override IWorkflowState CreateState() => this.database.CreateState();
}
