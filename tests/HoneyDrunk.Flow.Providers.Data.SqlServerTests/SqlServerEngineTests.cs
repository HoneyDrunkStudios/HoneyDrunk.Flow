using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.Contract;
using HoneyDrunk.Kernel.Abstractions.Context;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics;
using Xunit;

namespace HoneyDrunk.Flow.Providers.Data.SqlServerTests;

/// <summary>The real engine over the Data provider on the deployed table, through every transition of the shared scenario.</summary>
public sealed class SqlServerEngineTests : IDisposable
{
    private readonly SqlServerDatabase database = new();

    /// <summary>Every row the engine writes (each status, an in-flight mark, a stopped walk) passes the table's constraints.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_table_accepts_every_row_the_engine_writes()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ITelemetryActivityFactory>(new NoActivityFactory());
        services.AddFlowDataProvider(options => options.UseSqlServer(this.database.ConnectionString, sql => sql.EnableRetryOnFailure()));
        services.AddHoneyDrunkFlow<DataWorkflowState>();
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = provider.CreateAsyncScope();

        await EngineScenario.RunAsync(scope.ServiceProvider.GetRequiredService<IWorkflowEngine>(), this.database.CreateState());
    }

    /// <inheritdoc />
    public void Dispose() => this.database.Dispose();

    private sealed class NoActivityFactory : ITelemetryActivityFactory
    {
        public Activity? Start(string name, IReadOnlyDictionary<string, object?>? additionalTags = null) => null;

        public Activity? StartExplicit(string name, IGridContext gridContext, IOperationContext? operationContext = null, IReadOnlyDictionary<string, object?>? additionalTags = null) => null;
    }
}
