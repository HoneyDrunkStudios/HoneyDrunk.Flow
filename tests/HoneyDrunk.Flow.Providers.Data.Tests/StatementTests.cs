using HoneyDrunk.Flow.Abstractions;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;
using Xunit;
using static HoneyDrunk.Flow.Providers.Contract.TestInstances;

namespace HoneyDrunk.Flow.Providers.Data.Tests;

/// <summary>What the provider sends to the database, and what it lets escape when the database fails.</summary>
public sealed class StatementTests : IDisposable
{
    private readonly SqliteDatabase database = new();

    /// <summary>A find is one statement, a create is one insert, a save is one update and a delete is one delete.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Each_call_is_one_statement_and_a_save_never_reads_the_row_first()
    {
        var recorder = new Recorder();
        var state = this.database.CreateState(recorder);

        await state.TryCreateAsync(Instance());
        await state.FindAsync("order:42");
        await state.TrySaveAsync(Instance(revision: 2, status: WorkflowStatus.Waiting), 1);
        await state.DeleteAsync("order:42");

        Assert.Equal(["INSERT", "SELECT", "UPDATE", "DELETE"], recorder.Verbs());
    }

    /// <summary>A save that loses reads the row back once, to tell a lost compare-and-set from a changed identity.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_lost_save_is_one_update_and_one_read()
    {
        var state = this.database.CreateState();
        await state.TryCreateAsync(Instance());
        var recorder = new Recorder();

        var saved = await this.database.CreateState(recorder).TrySaveAsync(Instance(revision: 3), 2);

        Assert.False(saved);
        Assert.Equal(["UPDATE", "SELECT"], recorder.Verbs());
    }

    /// <summary>A failure that is not a taken id propagates without the entity, so no input reaches the exception.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_failed_create_that_is_not_a_taken_id_propagates_without_its_entity()
    {
        var state = this.database.CreateState(new Failing());

        var failure = await Assert.ThrowsAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(
            () => state.TryCreateAsync(Instance(input: Json("""{"secret":"FLOW-DATA-SENTINEL-6b2e"}"""))));

        Assert.Empty(failure.Entries);
        Assert.DoesNotContain("FLOW-DATA-SENTINEL-6b2e", failure.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("FLOW-DATA-SENTINEL-6b2e", failure.InnerException!.ToString(), StringComparison.Ordinal);
        Assert.Contains(nameof(FaultyDatabase), failure.InnerException.Message, StringComparison.Ordinal);
    }

    /// <summary>A refused insert that is not a key violation answers false while a row with that id exists, and changes nothing.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_refused_insert_while_the_id_exists_answers_false()
    {
        var stored = Instance(input: Json("""{"n":1}"""));
        await this.database.CreateState().TryCreateAsync(stored);

        var created = await this.database.CreateState(new Failing()).TryCreateAsync(Instance(input: Json("""{"n":2}"""), workflowName: "other-flow"));

        Assert.False(created);
        var found = await this.database.CreateState().FindAsync("order:42");
        Assert.Equal("order-fulfilment", found!.WorkflowName);
        Assert.Equal("""{"n":1}""", found.Input!.Value.GetRawText());
    }

    /// <summary>A stored status word that is not one of the eight is refused naming the column, not the value.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_stored_row_that_the_contract_does_not_allow_is_refused_without_its_content()
    {
        await this.database.CreateState().TryCreateAsync(Instance(input: Json("""{"n":1}""")));
        await using (var context = this.database.CreateContext())
        {
            var row = context.Instances.Single();
            row.Status = "FLOW-DATA-SENTINEL-6b2e";
            await context.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => this.database.CreateState().FindAsync("order:42"));

        Assert.Contains("Status", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("FLOW-DATA-SENTINEL-6b2e", refused.ToString(), StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose() => this.database.Dispose();

    private sealed class FaultyDatabase : DbException
    {
        public FaultyDatabase()
            : base("The database refused the statement near FLOW-DATA-SENTINEL-6b2e.")
        {
        }
    }

    private sealed class Failing : DbCommandInterceptor
    {
        public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result) => throw new FaultyDatabase();

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) => throw new FaultyDatabase();

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) =>
            command.CommandText.StartsWith("INSERT", StringComparison.Ordinal) ? throw new FaultyDatabase() : result;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            command.CommandText.StartsWith("INSERT", StringComparison.Ordinal) ? throw new FaultyDatabase() : new(result);
    }

    private sealed class Recorder : DbCommandInterceptor
    {
        private readonly List<string> statements = [];

        public string[] Verbs()
        {
            lock (this.statements)
            {
                return [.. this.statements.Select(text => text.TrimStart().Split(' ', 2)[0].ToUpperInvariant())];
            }
        }

        public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result) => this.Record(command, result);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) => new(this.Record(command, result));

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) => this.Record(command, result);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) => new(this.Record(command, result));

        private InterceptionResult<T> Record<T>(DbCommand command, InterceptionResult<T> result)
        {
            lock (this.statements)
            {
                this.statements.Add(command.CommandText);
            }

            return result;
        }
    }
}
