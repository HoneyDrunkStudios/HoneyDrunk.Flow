using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.InMemory;
using HoneyDrunk.Kernel.Abstractions.Context;
using HoneyDrunk.Kernel.Context;
using HoneyDrunk.Kernel.Hosting;
using HoneyDrunk.Kernel.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace HoneyDrunk.Flow.Canary;

/// <summary>Checks the engine's activities against HoneyDrunk.Kernel's real telemetry factory.</summary>
public sealed class KernelCanaryTests
{
    private const string CorrelationId = "corr-flow-canary";

    /// <summary>
    /// With Kernel's real activity factory registered, a two-step workflow completes and the listener sees one
    /// <c>flow.workflow</c> activity and two <c>flow.step</c> activities.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_engine_runs_a_workflow_under_Kernels_own_activity_factory()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHoneyDrunkNode(options =>
        {
            options.NodeId = new("flow-canary");
            options.SectorId = new("core");
            options.StudioId = new("test-studio");
            options.EnvironmentId = new("test");
        }).AddTelemetry();

        // A host with no HTTP request (a job) replaces the node's default accessor, which reads the request, with
        // Kernel's ambient one: one registration, the node's lifetime.
        services.Replace(ServiceDescriptor.Singleton<IGridContextAccessor, ScopedGridContextAccessor>());
        services.AddHoneyDrunkFlow<InMemoryWorkflowState>();
        await using var provider = services.BuildServiceProvider();

        var started = new List<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.OperationName.StartsWith("flow.", StringComparison.Ordinal))
                {
                    lock (started)
                    {
                        started.Add(activity.OperationName);
                    }
                }
            },
        };
        ActivitySource.AddActivityListener(listener);

        WorkflowSnapshot snapshot;
        await using (var scope = provider.CreateAsyncScope())
        {
            using (ScopedGridContextAccessor.SetContext(new GridContextSnapshot("flow-canary", "test-studio", "test", correlationId: CorrelationId)))
            {
                snapshot = await scope.ServiceProvider.GetRequiredService<IWorkflowEngine>().StartAsync(
                    new CanaryWorkflow(),
                    new WorkflowStart("order-1", JsonDocument.Parse("{}").RootElement.Clone(), CorrelationId));
            }
        }

        Assert.Equal(WorkflowStatus.Completed, snapshot.Status);
        string[] names;
        lock (started)
        {
            names = [.. started];
        }

        Assert.Single(names, name => name == "flow.workflow");
        Assert.Equal(2, names.Count(name => name == "flow.step"));
    }

    private sealed class CanaryWorkflow : IWorkflow
    {
        public string Name => "order-fulfilment";

        public int Version => 1;

        public IReadOnlyList<IWorkflowStep> Steps { get; } = [new CanaryStep("reserve"), new CanaryStep("charge")];
    }

    private sealed class CanaryStep(string name) : IWorkflowStep
    {
        public string Name { get; } = name;

        public StepRetry Retry => StepRetry.None;

        public ICompensation? Compensation => null;

        public Task<StepResult> ExecuteAsync(StepContext context, CancellationToken cancellationToken) =>
            Task.FromResult(StepResult.Completed());
    }
}
