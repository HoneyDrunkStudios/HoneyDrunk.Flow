using HoneyDrunk.Flow.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>
/// Maps <see cref="WorkflowInstanceEntity"/> to <c>flow.WorkflowInstance</c> with provider-neutral calls only. The
/// binary collations, check constraints and column descriptions are in the shipped SQL Server script.
/// </summary>
internal sealed class WorkflowInstanceEntityConfiguration : IEntityTypeConfiguration<WorkflowInstanceEntity>
{
    /// <summary>The longest stored status word.</summary>
    internal const int StatusLength = 12;

    /// <summary>The longest input, in characters: a JSON object of at most this many.</summary>
    internal const int InputLength = FlowLimits.MaxPayloadLength;

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WorkflowInstanceEntity> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("WorkflowInstance");
        builder.HasKey(row => row.Id).HasName("PK_WorkflowInstance");
        builder.Property(row => row.Id).HasMaxLength(FlowLimits.MaxInstanceIdLength).IsUnicode(false).IsRequired();
        builder.Property(row => row.WorkflowName).HasMaxLength(FlowLimits.MaxNameLength).IsUnicode(false).IsRequired();
        builder.Property(row => row.WorkflowVersion).IsRequired();
        builder.Property(row => row.Status).HasMaxLength(StatusLength).IsUnicode(false).IsRequired();
        builder.Property(row => row.CurrentStep).IsRequired();
        builder.Property(row => row.CurrentStepName).HasMaxLength(FlowLimits.MaxNameLength).IsUnicode(false);
        builder.Property(row => row.Attempt).IsRequired();
        builder.Property(row => row.IsStepInFlight).IsRequired();
        builder.Property(row => row.Code).HasMaxLength(FlowLimits.MaxCodeLength).IsUnicode(false);
        builder.Property(row => row.InputJson).HasMaxLength(InputLength).IsUnicode();
        builder.Property(row => row.StepsJson).IsUnicode().IsRequired();
        builder.Property(row => row.CorrelationId).HasMaxLength(FlowLimits.MaxIdentityLength).IsUnicode().IsRequired();
        builder.Property(row => row.CausationId).HasMaxLength(FlowLimits.MaxIdentityLength).IsUnicode();
        builder.Property(row => row.CreatedAt).IsRequired();
        builder.Property(row => row.ModifiedAt).IsRequired();
        builder.Property(row => row.Revision).IsRequired();
    }
}
