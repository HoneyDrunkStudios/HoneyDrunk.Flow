using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace HoneyDrunk.Flow;

/// <summary>Registers the HoneyDrunk.Flow runtime.</summary>
public static class FlowServiceCollectionExtensions
{
    /// <summary>
    /// Adds the workflow engine over a state provider. The provider is registered as its concrete type only, as a
    /// singleton and only if the host or the provider's own registration has not registered it already, so the two
    /// can be called in either order. <see cref="IWorkflowState"/> resolves per scope to a wrapper that runs each call
    /// over the provider in a telemetry activity, unless the host registered its own <see cref="IWorkflowState"/> first:
    /// that registration is kept, and the engine then runs over the host's state with no state activity.
    /// <see cref="IWorkflowEngine"/> is scoped over whichever is registered.
    /// <see cref="TimeProvider.System"/> is added unless the host registered a clock. The host supplies
    /// <see cref="ITelemetryActivityFactory"/> and logging. Calling it again changes nothing.
    /// </summary>
    /// <typeparam name="TState">The state provider type.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddHoneyDrunkFlow<TState>(this IServiceCollection services)
        where TState : class, IWorkflowState
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<TState>();
        services.TryAddScoped<IWorkflowState>(provider => new ObservedWorkflowState(
            provider.GetRequiredService<TState>(),
            typeof(TState).Name,
            provider.GetRequiredService<ITelemetryActivityFactory>()));
        services.TryAddScoped<IWorkflowEngine>(provider => new WorkflowEngine(
            provider.GetRequiredService<IWorkflowState>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ITelemetryActivityFactory>(),
            provider.GetRequiredService<ILogger<WorkflowEngine>>()));
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
