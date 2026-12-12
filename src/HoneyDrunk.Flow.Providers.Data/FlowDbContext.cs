using HoneyDrunk.Data.EntityFramework.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>
/// The workflow table in the <c>flow</c> schema. The context is internal: instances leave this package only through
/// <c>IWorkflowState</c>. A context whose options turn on sensitive data logging is refused when it is created,
/// because Entity Framework would then write inputs and step outputs into logs.
/// </summary>
internal sealed class FlowDbContext : HoneyDrunkDbContext
{
    /// <summary>The message of the refusal; it names the rule only.</summary>
    internal const string SensitiveDataLoggingRefused =
        "Sensitive data logging is on for the Flow provider's context. It would write stored inputs and step outputs into logs. Remove EnableSensitiveDataLogging from the options passed to AddFlowDataProvider.";

    /// <summary>Initializes a new instance of the <see cref="FlowDbContext"/> class.</summary>
    /// <param name="options">The context options.</param>
    /// <exception cref="InvalidOperationException">The options turn on sensitive data logging.</exception>
    public FlowDbContext(DbContextOptions<FlowDbContext> options)
        : base(RefuseSensitiveDataLogging(options))
    {
    }

    /// <summary>Gets the workflow instances.</summary>
    public DbSet<WorkflowInstanceEntity> Instances => this.Set<WorkflowInstanceEntity>();

    /// <inheritdoc />
    protected override string? Schema => "flow";

    /// <inheritdoc />
    protected override void ApplyConfigurations(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfiguration(new WorkflowInstanceEntityConfiguration());
    }

    private static DbContextOptions<FlowDbContext> RefuseSensitiveDataLogging(DbContextOptions<FlowDbContext> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.FindExtension<CoreOptionsExtension>()?.IsSensitiveDataLoggingEnabled == true)
        {
            throw new InvalidOperationException(SensitiveDataLoggingRefused);
        }

        return options;
    }
}
