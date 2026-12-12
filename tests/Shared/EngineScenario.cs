using HoneyDrunk.Flow.Abstractions;
using System.Text.Json;
using Xunit;

namespace HoneyDrunk.Flow.Providers.Contract;

/// <summary>
/// One scenario that drives the real engine over a state and reads the stored row after every transition: a start, a
/// wait, a pause, a resume, a retry, a failure with compensation, a compensation walk that stopped and was finished,
/// two cancels (the second continuing the first's walk) and a completed instance. A provider whose table refuses a row
/// the engine writes fails here, with the stored status named.
/// </summary>
public static class EngineScenario
{
    private const string Waiting = "awaiting_payment";

    /// <summary>Runs the scenario through <paramref name="engine"/>, which must run over <paramref name="state"/>.</summary>
    /// <param name="engine">The engine under test.</param>
    /// <param name="state">The state the engine saves to, read back after each transition.</param>
    /// <returns>A task.</returns>
    public static async Task RunAsync(IWorkflowEngine engine, IWorkflowState state)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(state);
        await RestingPausedRetriedAndCompletedAsync(engine, state);
        await FailedWithCompensationAsync(engine, state);
        await StoppedWalkFinishedByCompensateAsync(engine, state);
        await CancelledWithASecondCancelAsync(engine, state);
        await CancelledWhileWaitingAsync(engine, state);
    }

    private static async Task RestingPausedRetriedAndCompletedAsync(IWorkflowEngine engine, IWorkflowState state)
    {
        const string id = "order:1";
        var flow = new Flow();
        WorkflowInstance? seenInFlight = null;
        flow.Step("reserve").Then(async context =>
        {
            seenInFlight = await state.FindAsync(context.InstanceId);
            return StepResult.Completed(Output("reserve"));
        });
        flow.Step("charge").Then(_ => StepResult.Waiting(Waiting));
        flow.Step("ship").Then(_ => StepResult.Failed("carrier_busy"));

        await engine.StartAsync(flow, new WorkflowStart(id, Output("input"), "corr-1", "cause-1"));
        Assert.NotNull(seenInFlight);
        Assert.Equal(WorkflowStatus.Running, seenInFlight.Status);
        Assert.True(seenInFlight.IsStepInFlight);
        await AssertStoredAsync(state, id, WorkflowStatus.Waiting, Waiting, completedSteps: 1);

        await engine.PauseAsync(id, "customer_hold");
        await AssertStoredAsync(state, id, WorkflowStatus.Paused, "customer_hold", completedSteps: 1);

        StepResult ByName(StepContext context) => context.Signal?.Name == "payment-received" ? StepResult.Completed(Output("charge")) : StepResult.Waiting(Waiting);
        flow.Step("charge").Then(ByName).Then(ByName);
        await engine.ResumeAsync(flow, id, new WorkflowSignal("unpause"));
        await AssertStoredAsync(state, id, WorkflowStatus.Waiting, Waiting, completedSteps: 1);

        await engine.PauseAsync(id, "customer_hold");
        await engine.ResumeAsync(flow, id, new WorkflowSignal("payment-received", Output("payment")));

        await AssertStoredAsync(state, id, WorkflowStatus.Completed, null, completedSteps: 3);
        Assert.Equal(2, flow.Step("ship").Executions);
    }

    private static async Task FailedWithCompensationAsync(IWorkflowEngine engine, IWorkflowState state)
    {
        const string id = "order:2";
        var flow = new Flow();
        flow.Step("ship").Then(_ => StepResult.Failed("out_of_stock")).Then(_ => StepResult.Failed("out_of_stock"));

        var snapshot = await engine.StartAsync(flow, new WorkflowStart(id, null, "corr-1"));

        Assert.Equal(WorkflowStatus.Failed, snapshot.Status);
        var stored = await AssertStoredAsync(state, id, WorkflowStatus.Failed, "out_of_stock", completedSteps: 2);
        Assert.All(stored.Steps, step => Assert.NotNull(step.CompensatedAt));
        Assert.Equal(["charge", "reserve"], flow.Journal);
    }

    private static async Task StoppedWalkFinishedByCompensateAsync(IWorkflowEngine engine, IWorkflowState state)
    {
        const string id = "order:3";
        var flow = new Flow();
        flow.Step("ship").Then(_ => StepResult.Failed("out_of_stock")).Then(_ => StepResult.Failed("out_of_stock"));
        flow.Step("charge").Compensation.ThrowsOnce = true;

        await engine.StartAsync(flow, new WorkflowStart(id, null, "corr-1"));
        var stopped = await AssertStoredAsync(state, id, WorkflowStatus.Failing, "out_of_stock", completedSteps: 2);
        Assert.All(stopped.Steps, step => Assert.Null(step.CompensatedAt));

        await engine.CompensateAsync(flow, id);

        var finished = await AssertStoredAsync(state, id, WorkflowStatus.Failed, "out_of_stock", completedSteps: 2);
        Assert.All(finished.Steps, step => Assert.NotNull(step.CompensatedAt));
        Assert.Equal(["charge", "charge", "reserve"], flow.Journal);
    }

    private static async Task CancelledWithASecondCancelAsync(IWorkflowEngine engine, IWorkflowState state)
    {
        const string id = "order:4";
        var flow = new Flow();
        flow.Step("charge").Then(_ => StepResult.Waiting(Waiting));
        flow.Step("reserve").Compensation.ThrowsOnce = true;

        await engine.StartAsync(flow, new WorkflowStart(id, null, "corr-1"));
        await engine.CancelAsync(flow, id, "customer_request");
        await AssertStoredAsync(state, id, WorkflowStatus.Cancelling, "customer_request", completedSteps: 1);

        await engine.CancelAsync(flow, id, "duplicate_order");

        var stored = await AssertStoredAsync(state, id, WorkflowStatus.Cancelled, "customer_request", completedSteps: 1);
        Assert.NotNull(Assert.Single(stored.Steps).CompensatedAt);
        Assert.Equal(["reserve", "reserve"], flow.Journal);
    }

    private static async Task CancelledWhileWaitingAsync(IWorkflowEngine engine, IWorkflowState state)
    {
        const string id = "order:5";
        var flow = new Flow();
        flow.Step("charge").Then(_ => StepResult.Waiting(Waiting));

        await engine.StartAsync(flow, new WorkflowStart(id, null, "corr-1"));
        await engine.CancelAsync(flow, id, "customer_request");

        await AssertStoredAsync(state, id, WorkflowStatus.Cancelled, "customer_request", completedSteps: 1);
        Assert.Equal(["reserve"], flow.Journal);
    }

    private static async Task<WorkflowInstance> AssertStoredAsync(IWorkflowState state, string id, WorkflowStatus status, string? code, int completedSteps)
    {
        var stored = await state.FindAsync(id) ?? throw new Xunit.Sdk.XunitException($"The instance '{id}' is not stored.");
        Assert.Equal(status, stored.Status);
        Assert.Equal(code, stored.Code);
        Assert.Equal(completedSteps, stored.Steps.Count);
        Assert.False(stored.IsStepInFlight);
        return stored;
    }

    private static JsonElement Output(string name)
    {
        using var document = JsonDocument.Parse("{\"from\":\"" + name + "\"}");
        return document.RootElement.Clone();
    }

    private sealed class Flow : IWorkflow
    {
        private readonly List<ScenarioStep> steps;

        public Flow()
        {
            this.steps =
            [
                new ScenarioStep("reserve", new ScenarioCompensation("reserve", this.Journal), StepRetry.None),
                new ScenarioStep("charge", new ScenarioCompensation("charge", this.Journal), StepRetry.None),
                new ScenarioStep("ship", null, new StepRetry(2, TimeSpan.Zero)),
            ];
        }

        public string Name => "order-fulfilment";

        public int Version => 1;

        public IReadOnlyList<IWorkflowStep> Steps => this.steps;

        public List<string> Journal { get; } = [];

        public ScenarioStep Step(string name) => this.steps.Single(step => step.Name == name);
    }

    private sealed class ScenarioStep(string name, ScenarioCompensation? compensation, StepRetry retry) : IWorkflowStep
    {
        private readonly Queue<Func<StepContext, Task<StepResult>>> script = new();

        public string Name => name;

        public StepRetry Retry => retry;

        ICompensation? IWorkflowStep.Compensation => compensation;

        public ScenarioCompensation Compensation => compensation ?? throw new InvalidOperationException("This step has no compensation.");

        public int Executions { get; private set; }

        public ScenarioStep Then(Func<StepContext, StepResult> answer) => this.Then(context => Task.FromResult(answer(context)));

        public ScenarioStep Then(Func<StepContext, Task<StepResult>> answer)
        {
            this.script.Enqueue(answer);
            return this;
        }

        public Task<StepResult> ExecuteAsync(StepContext context, CancellationToken cancellationToken)
        {
            this.Executions++;
            return this.script.Count > 0 ? this.script.Dequeue()(context) : Task.FromResult(StepResult.Completed(Output(name)));
        }
    }

    private sealed class ScenarioCompensation(string stepName, List<string> journal) : ICompensation
    {
        public bool ThrowsOnce { get; set; }

        public Task CompensateAsync(CompensationContext context, CancellationToken cancellationToken)
        {
            journal.Add(stepName);
            if (this.ThrowsOnce)
            {
                this.ThrowsOnce = false;
                throw new InvalidOperationException("The compensation could not run.");
            }

            return Task.CompletedTask;
        }
    }
}
