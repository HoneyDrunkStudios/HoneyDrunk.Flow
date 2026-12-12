using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.Contract;

namespace HoneyDrunk.Flow.Providers.Data.SqlServerTests;

/// <summary>
/// The state contract against the Data provider on SQL Server, over the shipped table scripts. Each
/// <see cref="CreateState"/> is a new state over the same database, so the contract's racing writers meet on
/// SQL Server's own locks and its primary key.
/// </summary>
public sealed class SqlServerDataWorkflowStateTests : WorkflowStateContract, IDisposable
{
    private readonly SqlServerDatabase database = new();

    /// <inheritdoc />
    public void Dispose() => this.database.Dispose();

    /// <inheritdoc />
    protected override IWorkflowState CreateState() => this.database.CreateState();
}
