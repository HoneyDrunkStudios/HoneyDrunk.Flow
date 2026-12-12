using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.Contract;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HoneyDrunk.Flow.Providers.Data.Tests;

/// <summary>The real engine over the Data provider on SQLite, through every transition of the shared scenario.</summary>
public sealed class EngineOverDataTests : IDisposable
{
    private readonly SqliteDatabase database = new();

    /// <summary>The engine, composed as a host composes it, saves every row the scenario produces and reads each back.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_engine_runs_the_shared_scenario_over_the_provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ITelemetryActivityFactory>(new NullTelemetryActivityFactory());
        services.AddFlowDataProvider(options => this.database.Configure(options));
        services.AddHoneyDrunkFlow<DataWorkflowState>();
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = provider.CreateAsyncScope();

        await EngineScenario.RunAsync(scope.ServiceProvider.GetRequiredService<IWorkflowEngine>(), this.database.CreateState());
    }

    /// <inheritdoc />
    public void Dispose() => this.database.Dispose();
}
