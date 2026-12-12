using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.InMemory;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>Service registration.</summary>
public sealed class RegistrationTests
{
    /// <summary>The engine and the observing state resolve per scope over one singleton state, and the composition validates.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_engine_and_the_state_resolve_from_a_scope()
    {
        var collection = Compose();
        collection.AddHoneyDrunkFlow<InMemoryWorkflowState>();
        await using var services = collection.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(collection, item => item.ServiceType == typeof(InMemoryWorkflowState)).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(collection, item => item.ServiceType == typeof(IWorkflowState)).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(collection, item => item.ServiceType == typeof(IWorkflowEngine)).Lifetime);
        Assert.Single(collection, item => item.ServiceType == typeof(TimeProvider));

        await using var first = services.CreateAsyncScope();
        await using var second = services.CreateAsyncScope();
        var state = Assert.IsType<ObservedWorkflowState>(first.ServiceProvider.GetRequiredService<IWorkflowState>());
        Assert.Same(state, first.ServiceProvider.GetRequiredService<IWorkflowState>());
        Assert.NotSame(state, second.ServiceProvider.GetRequiredService<IWorkflowState>());
        var engine = Assert.IsType<WorkflowEngine>(first.ServiceProvider.GetRequiredService<IWorkflowEngine>());
        Assert.NotSame(engine, second.ServiceProvider.GetRequiredService<IWorkflowEngine>());

        var snapshot = await engine.StartAsync(ScriptedWorkflow.Usual(), EngineRig.StartOf());
        Assert.Equal(WorkflowStatus.Completed, snapshot.Status);
        var stored = await services.GetRequiredService<InMemoryWorkflowState>().FindAsync("order:42");
        Assert.Equal(WorkflowStatus.Completed, stored!.Status);
        var seenBySecond = await second.ServiceProvider.GetRequiredService<IWorkflowEngine>().GetStatusAsync("order:42");
        Assert.Equal(WorkflowStatus.Completed, seenBySecond!.Status);
    }

    /// <summary>A clock the host registered first is the one the engine uses and the only one registered.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_hosts_own_TimeProvider_is_kept()
    {
        var host = new FakeTimeProvider(EngineRig.Start);
        var collection = Compose(host);
        collection.AddHoneyDrunkFlow<InMemoryWorkflowState>();
        await using var services = collection.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        Assert.Single(collection, item => item.ServiceType == typeof(TimeProvider));
        Assert.Same(host, services.GetRequiredService<TimeProvider>());
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IWorkflowEngine>().StartAsync(ScriptedWorkflow.Usual(), EngineRig.StartOf());
        var stored = await services.GetRequiredService<InMemoryWorkflowState>().FindAsync("order:42");
        Assert.Equal(EngineRig.Start, stored!.CreatedAt);
    }

    /// <summary>With no host clock the system clock is registered.</summary>
    [Fact]
    public void The_system_clock_is_registered_when_the_host_has_none()
    {
        var collection = Compose(null);
        collection.AddHoneyDrunkFlow<InMemoryWorkflowState>();

        var clock = Assert.Single(collection, item => item.ServiceType == typeof(TimeProvider));
        Assert.Same(TimeProvider.System, clock.ImplementationInstance);
    }

    /// <summary>A state the host registered first is the instance every scope reaches.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_state_the_host_registered_first_is_kept()
    {
        var provided = new InMemoryWorkflowState();
        var collection = Compose();
        collection.AddSingleton(provided);
        collection.AddHoneyDrunkFlow<InMemoryWorkflowState>();
        await using var services = collection.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        Assert.Single(collection, item => item.ServiceType == typeof(InMemoryWorkflowState));
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IWorkflowEngine>().StartAsync(ScriptedWorkflow.Usual(), EngineRig.StartOf());
        Assert.NotNull(await provided.FindAsync("order:42"));
    }

    /// <summary>A second registration adds no descriptor and changes none.</summary>
    [Fact]
    public void A_second_registration_changes_nothing()
    {
        var collection = Compose();
        collection.AddHoneyDrunkFlow<InMemoryWorkflowState>();
        var before = Snapshot(collection);

        collection.AddHoneyDrunkFlow<InMemoryWorkflowState>();

        Assert.Equal(before, Snapshot(collection));
    }

    /// <summary>A null service collection is refused.</summary>
    [Fact]
    public void Registration_refuses_a_null_service_collection()
    {
        Assert.Throws<ArgumentNullException>(() => FlowServiceCollectionExtensions.AddHoneyDrunkFlow<InMemoryWorkflowState>(null!));
    }

    private static Described[] Snapshot(IServiceCollection services) =>
        [.. services.Select(item => new Described(item.ServiceType, item.ImplementationType, item.Lifetime, item.ImplementationFactory, item.ImplementationInstance))];

    private static ServiceCollection Compose(TimeProvider? clock = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddScoped<ITelemetryActivityFactory, RecordingTelemetryActivityFactory>();
        if (clock is not null)
        {
            services.AddSingleton(clock);
        }

        return services;
    }

    private sealed record Described(Type ServiceType, Type? ImplementationType, ServiceLifetime Lifetime, object? Factory, object? Instance);
}
