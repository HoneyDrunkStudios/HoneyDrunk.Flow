using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.InMemory;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.RegularExpressions;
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

        // Not in the README: a resume with another signal name leaves the instance waiting.
        var other = await engine.ResumeAsync(workflow, "order:42", new WorkflowSignal("unpause"));
        var done = await engine.ResumeAsync(workflow, "order:42", new WorkflowSignal("payment-received"));

        // The README's example ends here.
        Assert.Equal(WorkflowStatus.Waiting, resting.Status);
        Assert.Equal("charge", resting.CurrentStep);
        Assert.Equal("awaiting_payment", resting.Code);
        Assert.Equal(WorkflowStatus.Waiting, other.Status);
        Assert.Equal("charge", other.CurrentStep);
        Assert.Equal("awaiting_payment", other.Code);
        Assert.Equal(WorkflowStatus.Completed, done.Status);
    }

    /// <summary>Every code line of the README's example block is a line of this file, so the two cannot drift apart.</summary>
    [Fact]
    public void The_README_example_is_the_code_in_this_file()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Join(root.FullName, "HoneyDrunk.Flow.slnx")))
        {
            root = root.Parent ?? throw new InvalidOperationException("The repository root was not found.");
        }

        var readme = File.ReadAllText(Path.Join(root.FullName, "README.md"));
        var block = Regex.Match(readme, @"## An example.*?```csharp\r?\n(.*?)```", RegexOptions.Singleline).Groups[1].Value;
        var ours = File.ReadAllLines(Path.Join(root.FullName, "tests", "HoneyDrunk.Flow.Tests", "ReadmeExampleTests.cs"))
            .Select(line => line.Trim().Replace("private ", string.Empty, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var shown = block.Split('\n')
            .Select(line => Regex.Replace(line, @"\s*//.*$", string.Empty).Trim())
            .Where(line => line.Length > 0 && line != "{" && line != "}")
            .ToArray();

        Assert.True(shown.Length >= 14, "The README example block was not found.");
        Assert.All(shown, line => Assert.Contains(line, ours));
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
            Task.FromResult(waitsFor is not null && context.Signal?.Name != "payment-received" ? StepResult.Waiting(waitsFor) : StepResult.Completed());
    }
}
