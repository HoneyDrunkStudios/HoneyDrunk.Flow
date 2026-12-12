using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HoneyDrunk.Flow.Providers.Data.Tests;

/// <summary>
/// A throwaway SQLite file with the workflow table, made from the Entity Framework model. Each context opens its
/// own connection, so concurrent calls do not share one. SQLite has no schemas: the provider ignores the
/// <c>flow</c> schema name and the table is created unqualified.
/// </summary>
internal sealed class SqliteDatabase : IDisposable
{
    private readonly string path = Path.Join(Path.GetTempPath(), "flow-" + Guid.NewGuid().ToString("N") + ".db");

    /// <summary>Initializes a new instance of the <see cref="SqliteDatabase"/> class and creates the table.</summary>
    public SqliteDatabase()
    {
        this.ConnectionString = $"Data Source={this.path};Default Timeout=30;Pooling=False";
        using var context = this.CreateContext();
        context.Database.EnsureCreated();
    }

    /// <summary>Gets the connection string of the file.</summary>
    public string ConnectionString { get; }

    /// <summary>Points context options at this file.</summary>
    /// <param name="options">The options to configure.</param>
    /// <param name="interceptors">Interceptors to attach.</param>
    public void Configure(DbContextOptionsBuilder options, params IInterceptor[] interceptors)
    {
        options.UseSqlite(this.ConnectionString);
        if (interceptors.Length > 0)
        {
            options.AddInterceptors(interceptors);
        }
    }

    /// <summary>Creates a context over this file.</summary>
    /// <param name="interceptors">Interceptors to attach.</param>
    /// <returns>The context.</returns>
    public FlowDbContext CreateContext(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<FlowDbContext>();
        this.Configure(options, interceptors);
        return new FlowDbContext(options.Options);
    }

    /// <summary>Creates the state over this file, built from a plain context factory.</summary>
    /// <param name="interceptors">Interceptors to attach to every context the state opens.</param>
    /// <returns>The state.</returns>
    public DataWorkflowState CreateState(params IInterceptor[] interceptors) => new(new WorkflowDataService(new ContextFactory(this, interceptors)));

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            File.Delete(this.path);
        }
        catch (IOException)
        {
            // A connection is still closing on another thread; the temp folder is cleaned eventually.
        }
    }

    private sealed class ContextFactory(SqliteDatabase database, IInterceptor[] interceptors) : IDbContextFactory<FlowDbContext>
    {
        public FlowDbContext CreateDbContext() => database.CreateContext(interceptors);
    }
}
