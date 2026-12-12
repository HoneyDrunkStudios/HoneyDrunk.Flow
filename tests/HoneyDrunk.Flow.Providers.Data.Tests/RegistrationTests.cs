using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using Xunit;
using static HoneyDrunk.Flow.Providers.Contract.TestInstances;

namespace HoneyDrunk.Flow.Providers.Data.Tests;

/// <summary>How a host composes the provider, and what survives a restart.</summary>
public sealed class RegistrationTests : IDisposable
{
    private readonly SqliteDatabase database = new();

    /// <summary>
    /// The provider behind the runtime, registered in either order: a two-step workflow completes, and a second
    /// scope's status call reads the instance from the database.
    /// </summary>
    /// <param name="providerFirst">Whether the provider is registered before the runtime.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_provider_composes_with_the_runtime(bool providerFirst)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ITelemetryActivityFactory>(new NullTelemetryActivityFactory());
        if (providerFirst)
        {
            services.AddFlowDataProvider(options => this.database.Configure(options));
            services.AddHoneyDrunkFlow<DataWorkflowState>();
        }
        else
        {
            services.AddHoneyDrunkFlow<DataWorkflowState>();
            services.AddFlowDataProvider(options => this.database.Configure(options));
        }

        var descriptor = Assert.Single(services, candidate => candidate.ServiceType == typeof(DataWorkflowState));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        var workflow = new TwoStepWorkflow();

        await using (var scope = provider.CreateAsyncScope())
        {
            var snapshot = await scope.ServiceProvider.GetRequiredService<IWorkflowEngine>().StartAsync(
                workflow,
                new WorkflowStart("order:1", JsonDocument.Parse("""{"customer":"c-9"}""").RootElement.Clone(), "corr-1"));

            Assert.Equal(WorkflowStatus.Completed, snapshot.Status);
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var snapshot = await scope.ServiceProvider.GetRequiredService<IWorkflowEngine>().GetStatusAsync("order:1");

            Assert.NotNull(snapshot);
            Assert.Equal(WorkflowStatus.Completed, snapshot.Status);
            Assert.Equal("order-fulfilment", snapshot.WorkflowName);
        }

        var stored = await this.database.CreateState().FindAsync("order:1");
        Assert.Equal(["reserve", "charge"], stored!.Steps.Select(step => step.Name));
    }

    /// <summary>Calling the registration twice changes nothing: one provider registration and one context factory.</summary>
    [Fact]
    public void Registering_twice_changes_nothing()
    {
        var once = new ServiceCollection();
        once.AddFlowDataProvider(options => this.database.Configure(options));
        var twice = new ServiceCollection();
        twice.AddFlowDataProvider(options => this.database.Configure(options));
        twice.AddFlowDataProvider(options => this.database.Configure(options));

        Assert.Equal(once.Count, twice.Count);
        Assert.Single(twice, candidate => candidate.ServiceType == typeof(DataWorkflowState));
    }

    /// <summary>
    /// A host that turns on sensitive data logging is refused when the context is created, because Entity
    /// Framework would write inputs and step outputs into logs; nothing is stored and the message holds no content.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Sensitive_data_logging_is_refused()
    {
        var services = new ServiceCollection();
        services.AddFlowDataProvider(options =>
        {
            this.database.Configure(options);
            options.EnableSensitiveDataLogging();
        });
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var instance = Instance(input: Json("""{"secret":"never logged"}"""));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.GetRequiredService<DataWorkflowState>().TryCreateAsync(instance));
        var direct = Assert.Throws<InvalidOperationException>(
            () => new FlowDbContext(new DbContextOptionsBuilder<FlowDbContext>().UseSqlite(this.database.ConnectionString).EnableSensitiveDataLogging().Options));

        Assert.Contains("sensitive data logging", refused.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("never logged", refused.ToString(), StringComparison.Ordinal);
        Assert.Equal(refused.Message, direct.Message);
        Assert.Null(await this.database.CreateState().FindAsync("order:42"));
    }

    /// <summary>The registration refuses null arguments.</summary>
    [Fact]
    public void Registration_refuses_null_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => FlowDataServiceCollectionExtensions.AddFlowDataProvider(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddFlowDataProvider(null!));
    }

    /// <inheritdoc />
    public void Dispose() => this.database.Dispose();

    private sealed class TwoStepWorkflow : IWorkflow
    {
        public string Name => "order-fulfilment";

        public int Version => 1;

        public IReadOnlyList<IWorkflowStep> Steps { get; } = [new DoneStep("reserve"), new DoneStep("charge")];
    }

    private sealed class DoneStep(string name) : IWorkflowStep
    {
        public string Name { get; } = name;

        public StepRetry Retry => StepRetry.None;

        public ICompensation? Compensation => null;

        public Task<StepResult> ExecuteAsync(StepContext context, CancellationToken cancellationToken) =>
            Task.FromResult(StepResult.Completed(JsonDocument.Parse("""{"ok":true}""").RootElement.Clone()));
    }
}
