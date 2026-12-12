using HoneyDrunk.Flow.Abstractions;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>
/// The queries and commands of the workflow table. Each call opens a context of its own from the factory and
/// tracks nothing; a save is one conditional <c>UPDATE</c> that never loads the row first, a create is one insert
/// (a refused one is followed by one read by key on a fresh context), and a delete is one <c>DELETE</c> by key. It
/// starts no activity and logs nothing, and no exception or message it makes carries an instance's input or a
/// step's output.
/// </summary>
internal sealed partial class WorkflowDataService
{
    private readonly IDbContextFactory<FlowDbContext> contexts;

    /// <summary>Initializes a new instance of the <see cref="WorkflowDataService"/> class.</summary>
    /// <param name="contexts">The factory of the provider's contexts.</param>
    public WorkflowDataService(IDbContextFactory<FlowDbContext> contexts)
    {
        this.contexts = contexts ?? throw new ArgumentNullException(nameof(contexts));
    }

    /// <summary>Finds an instance by id.</summary>
    /// <param name="instanceId">The id.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The instance, or null.</returns>
    public async Task<WorkflowInstance?> FindAsync(string instanceId, CancellationToken cancellationToken)
    {
        if (!FitsInstanceId(instanceId))
        {
            return null;
        }

        await using var context = await this.contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.Instances.AsNoTracking()
            .Where(candidate => candidate.Id == instanceId)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return row is null ? null : WorkflowInstanceRows.ToInstance(row);
    }

    /// <summary>Creates an instance at revision 1.</summary>
    /// <param name="instance">The instance.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>True when created; false when the id was taken.</returns>
    public async Task<bool> TryCreateAsync(WorkflowInstance instance, CancellationToken cancellationToken)
    {
        var toStore = WorkflowStateRules.ForCreate(instance);
        var row = WorkflowInstanceRows.ToRow(toStore);
        await using var context = await this.contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.Instances.Add(row);
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException error)
        {
            // The key is the provider-neutral witness: a refused insert answers false when a row with that id
            // exists, because "false" means exactly that. The package names no database driver, so it cannot
            // tell a key violation from another refusal while the row is there. The read uses a fresh context,
            // since the failed one may be unusable. Any other refusal is re-thrown with a fixed message and
            // without the entity or the database's own text, which can quote a value.
            await using var fresh = await this.contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            if (await fresh.Instances.AsNoTracking().AnyAsync(candidate => candidate.Id == toStore.InstanceId, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            throw new DbUpdateException("The workflow instance could not be stored.", DatabaseRefusalException.From(error.InnerException));
        }
    }

    /// <summary>Saves an instance when the stored revision is the expected one.</summary>
    /// <param name="instance">The instance.</param>
    /// <param name="expectedRevision">The revision the caller read.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>True when one row changed.</returns>
    public async Task<bool> TrySaveAsync(WorkflowInstance instance, long expectedRevision, CancellationToken cancellationToken)
    {
        var toStore = WorkflowStateRules.ForSave(instance, expectedRevision);
        var row = WorkflowInstanceRows.ToRow(toStore);
        await using var context = await this.contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // One statement: the identity columns are in the predicate, so a save that changes the workflow or the
        // creation instant matches no row, exactly like a lost compare-and-set. Only that miss reads the row back.
        var changed = await context.Instances
            .Where(candidate => candidate.Id == row.Id
                && candidate.Revision == expectedRevision
                && candidate.WorkflowName == row.WorkflowName
                && candidate.WorkflowVersion == row.WorkflowVersion
                && candidate.CreatedAt == row.CreatedAt)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(candidate => candidate.Status, row.Status)
                    .SetProperty(candidate => candidate.CurrentStep, row.CurrentStep)
                    .SetProperty(candidate => candidate.CurrentStepName, row.CurrentStepName)
                    .SetProperty(candidate => candidate.Attempt, row.Attempt)
                    .SetProperty(candidate => candidate.IsStepInFlight, row.IsStepInFlight)
                    .SetProperty(candidate => candidate.Code, row.Code)
                    .SetProperty(candidate => candidate.InputJson, row.InputJson)
                    .SetProperty(candidate => candidate.StepsJson, row.StepsJson)
                    .SetProperty(candidate => candidate.CorrelationId, row.CorrelationId)
                    .SetProperty(candidate => candidate.CausationId, row.CausationId)
                    .SetProperty(candidate => candidate.ModifiedAt, row.ModifiedAt)
                    .SetProperty(candidate => candidate.Revision, row.Revision),
                cancellationToken)
            .ConfigureAwait(false);
        if (changed > 0)
        {
            return true;
        }

        var stored = await context.Instances.AsNoTracking()
            .Where(candidate => candidate.Id == row.Id)
            .Select(candidate => new { candidate.Revision, candidate.WorkflowName, candidate.WorkflowVersion, candidate.CreatedAt })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (stored is not null && stored.Revision == expectedRevision)
        {
            // The revision matched, so the miss was a change of identity: the shared rule names it.
            WorkflowStateRules.CheckSameIdentity(
                toStore with { WorkflowName = stored.WorkflowName, WorkflowVersion = stored.WorkflowVersion, CreatedAt = stored.CreatedAt },
                toStore);
        }

        return false;
    }

    /// <summary>Deletes an instance by id.</summary>
    /// <param name="instanceId">The id.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>True when a row went.</returns>
    public async Task<bool> DeleteAsync(string instanceId, CancellationToken cancellationToken)
    {
        if (!FitsInstanceId(instanceId))
        {
            return false;
        }

        await using var context = await this.contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var removed = await context.Instances
            .Where(candidate => candidate.Id == instanceId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        return removed > 0;
    }

    /// <summary>
    /// Tells whether an id could have been stored. An id outside the grammar is answered without a query, so
    /// SQL Server's comparison, which ignores trailing spaces even under a binary collation, can never match it
    /// to a different stored id.
    /// </summary>
    private static bool FitsInstanceId(string instanceId) => InstanceIdPattern().IsMatch(instanceId);

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9._:-]{0,127}\z", RegexOptions.CultureInvariant)]
    private static partial Regex InstanceIdPattern();
}
