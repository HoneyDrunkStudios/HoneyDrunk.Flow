using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.InMemory;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>
/// The example in the root README, run as written. The README shows the step, the workflow and the two calls
/// below; if one changes, change the other, so the README cannot describe an API that is not there.
/// </summary>
public sealed class ReadmeExampleTests
{
    /// <summary>The order workflow rests at its payment step, then finishes when the payment signal arrives.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_README_example_rests_at_payment_and_finishes_on_the_signal()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddScoped<ITelemetryActivityFactory, RecordingTelemetryActivityFactory>();
        services.AddHoneyDrunkFlow<InMemoryWorkflowState>();
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = provider.CreateAsyncScope();

        // The README's example starts here.
        var engine = scope.ServiceProvider.GetRequiredService<IWorkflowEngine>();
        var workflow = new OrderFulfilment();

        var resting = await engine.StartAsync(workflow, new WorkflowStart("order:42", null, "corr-1"));
        var done = await engine.ResumeAsync(workflow, "order:42", new WorkflowSignal("payment-received"));

        // The README's example ends here.
        Assert.Equal(WorkflowStatus.Waiting, resting.Status);
        Assert.Equal("charge", resting.CurrentStep);
        Assert.Equal("awaiting_payment", resting.Code);
        Assert.Equal(WorkflowStatus.Completed, done.Status);
    }

    private sealed class OrderFulfilment : IWorkflow
    {
        public string Name => "order-fulfilment";

        public int Version => 1;

        public IReadOnlyList<IWorkflowStep> Steps { get; } = [new OrderStep("reserve"), new OrderStep("charge", waitsFor: "awaiting_payment"), new OrderStep("ship")];
    }

    private sealed class OrderStep(string name, string? waitsFor = null) : IWorkflowStep
    {
        public string Name => name;

        public StepRetry Retry => StepRetry.None;

        public ICompensation? Compensation => null;

        public Task<StepResult> ExecuteAsync(StepContext context, CancellationToken cancellationToken) =>
            Task.FromResult(waitsFor is not null && context.Signal is null ? StepResult.Waiting(waitsFor) : StepResult.Completed());
    }
}
