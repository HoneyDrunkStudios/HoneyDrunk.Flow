using HoneyDrunk.Data.Abstractions.Transactions;
using HoneyDrunk.Data.EntityFramework.Registration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>Registers the durable workflow state provider.</summary>
public static class FlowDataServiceCollectionExtensions
{
    /// <summary>
    /// Registers the workflow table's context through HoneyDrunk.Data and <see cref="DataWorkflowState"/> as a
    /// singleton. Compose it behind the runtime with <c>AddHoneyDrunkFlow&lt;DataWorkflowState&gt;()</c>, called
    /// before or after this method. The host's database project carries the table (the script ships in this
    /// package's <c>sql/</c> folder); this package ships no migrations. Calling it again changes nothing.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureDbContext">
    /// Configures the database provider, for example <c>UseSqlServer(connection, sql =&gt; sql.EnableRetryOnFailure())</c>.
    /// Sensitive data logging must stay off: with it on, Entity Framework writes parameter values, which are
    /// inputs and step outputs, into logs, so the context refuses to be created.
    /// </param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddFlowDataProvider(this IServiceCollection services, Action<DbContextOptionsBuilder> configureDbContext)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureDbContext);
        if (services.Any(descriptor => descriptor.ServiceType == typeof(WorkflowDataService)))
        {
            return services;
        }

        var hostOwnsUnitOfWork = services.Any(descriptor => descriptor.ServiceType == typeof(IUnitOfWork));
        var hostOwnsUnitOfWorkFactory = services.Any(descriptor => descriptor.ServiceType == typeof(IUnitOfWorkFactory));

        // The correlation interceptor is off: it reads a scoped diagnostics context, which the singleton options
        // cannot resolve in a host that validates scopes.
        services.AddHoneyDrunkDataEntityFramework<FlowDbContext>(
            configureDbContext,
            efOptions => efOptions.EnableCorrelationInterceptor = false);
        KeepOptionsConfigurationSingleton(services);

        // HoneyDrunk.Data gives its non-generic unit of work to the first context registered. That must never be
        // the Flow context: a host that registers its own context later would save through the wrong one,
        // silently, and would hold a handle on the Flow table.
        if (!hostOwnsUnitOfWork)
        {
            services.RemoveAll<IUnitOfWork>();
        }

        if (!hostOwnsUnitOfWorkFactory)
        {
            services.RemoveAll<IUnitOfWorkFactory>();
        }

        // The runtime registers the provider type with TryAdd and resolves it by that type, so this registration
        // must be the only one whichever method the host calls first.
        services.TryAddSingleton<WorkflowDataService>();
        services.RemoveAll<DataWorkflowState>();
        services.AddSingleton(provider => new DataWorkflowState(provider.GetRequiredService<WorkflowDataService>()));
        return services;
    }

    /// <summary>
    /// HoneyDrunk.Data registers the context both as a singleton factory and as a scoped context, which leaves the
    /// singleton options depending on a scoped options configuration. A host that validates scopes (the default in
    /// the Development environment) then cannot create a context from the factory. The configuration holds only
    /// the host's delegate, so it is safe as a singleton.
    /// </summary>
    private static void KeepOptionsConfigurationSingleton(IServiceCollection services)
    {
        for (var i = 0; i < services.Count; i++)
        {
            var descriptor = services[i];
            if (descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<FlowDbContext>)
                && descriptor.Lifetime != ServiceLifetime.Singleton
                && descriptor.ImplementationFactory is { } factory)
            {
                services[i] = ServiceDescriptor.Singleton(descriptor.ServiceType, factory);
            }
        }
    }
}
