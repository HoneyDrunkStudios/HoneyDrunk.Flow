using HoneyDrunk.Flow.Abstractions;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>Pausing and cancelling an instance, and the refusals and no-ops around them.</summary>
public sealed class PauseAndCancelTests
{
    /// <summary>A waiting instance is paused with the reason and a resume then runs its step.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_waiting_instance_can_be_paused_and_resumed()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment"));
        await rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        var waiting = await rig.StoredAsync();
        rig.Time.Advance(TimeSpan.FromMinutes(1));

        var paused = await rig.Engine.PauseAsync("order:42", "customer_request");

        Assert.Equal(WorkflowStatus.Paused, paused.Status);
        Assert.Equal("customer_request", paused.Code);
        Assert.Equal("charge", paused.CurrentStep);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Paused, stored.Status);
        Assert.Equal("customer_request", stored.Code);
        Assert.Equal(waiting.Revision + 1, stored.Revision);
        Assert.Equal(EngineRig.Start.AddMinutes(1), stored.ModifiedAt);

        var resumed = await rig.Engine.ResumeAsync(workflow, "order:42", new WorkflowSignal("payment_received"));

        Assert.Equal(WorkflowStatus.Completed, resumed.Status);
        Assert.Equal(2, workflow.Step("charge").Contexts.Count);
    }

    /// <summary>A pause keeps the in-flight mark as stored, so the later resume tells the step it was interrupted.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_paused_instance_keeps_its_in_flight_mark()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        await rig.SeedAsync(workflow, WorkflowStatus.Running, 1, inFlight: true);

        var paused = await rig.Engine.PauseAsync("order:42", "customer_request");

        Assert.Equal(WorkflowStatus.Paused, paused.Status);
        var stored = await rig.StoredAsync();
        Assert.True(stored.IsStepInFlight);
        Assert.Equal(2, stored.Revision);

        await rig.Engine.ResumeAsync(workflow, "order:42", new WorkflowSignal("payment_received"));

        Assert.True(Assert.Single(workflow.Step("charge").Contexts).WasInterrupted);
    }

    /// <summary>An instance whose walk stopped cannot be paused.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Pause_while_failing_is_refused()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve");
        flow.Workflow.Step("ship").Then(StepResult.Failed("out_of_stock"));
        flow.Compensation("reserve").Throws = true;
        await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());
        var before = await rig.StoredAsync();

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.PauseAsync("order:42", "customer_request"));

        Assert.Equal(FlowRefusals.NotPausable, refusal.Code);
        Assert.Equal(before, await rig.StoredAsync());
    }

    /// <summary>An instance that is cancelling cannot be paused either.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Pause_while_cancelling_is_refused()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        await rig.SeedAsync(workflow, WorkflowStatus.Cancelling, 1);

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.PauseAsync("order:42", "customer_request"));

        Assert.Equal(FlowRefusals.NotPausable, refusal.Code);
    }

    /// <summary>A pause of an instance already paused or finished returns it unchanged and saves nothing.</summary>
    /// <param name="status">The stored status.</param>
    /// <param name="completedSteps">How many steps are completed.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(WorkflowStatus.Paused, 1)]
    [InlineData(WorkflowStatus.Completed, 3)]
    [InlineData(WorkflowStatus.Failed, 1)]
    [InlineData(WorkflowStatus.Cancelled, 1)]
    public async Task Pause_of_a_paused_or_finished_instance_changes_nothing(WorkflowStatus status, int completedSteps)
    {
        var rig = new EngineRig();
        var seeded = await rig.SeedAsync(ScriptedWorkflow.Usual(), status, completedSteps);

        var snapshot = await rig.Engine.PauseAsync("order:42", "customer_request");

        Assert.Equal(status, snapshot.Status);
        Assert.Equal(seeded.Code, snapshot.Code);
        Assert.Equal(seeded, await rig.StoredAsync());
    }

    /// <summary>Pause and cancel of an instance that does not exist are refused.</summary>
    /// <param name="operation">The engine operation.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("pause")]
    [InlineData("cancel")]
    public async Task Pause_or_cancel_of_an_unknown_instance_is_refused(string operation)
    {
        var rig = new EngineRig();

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => operation == "pause"
            ? rig.Engine.PauseAsync("order:42", "customer_request")
            : rig.Engine.CancelAsync(ScriptedWorkflow.Usual(), "order:42", "customer_request"));

        Assert.Equal(FlowRefusals.UnknownInstance, refusal.Code);
    }

    /// <summary>A cancel compensates the completed steps, then ends Cancelled with the reason as its code.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Cancel_compensates_then_ends_cancelled_with_the_reason()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve", "charge");
        flow.Workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment"));
        await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());
        rig.Time.Advance(TimeSpan.FromMinutes(1));

        var snapshot = await rig.Engine.CancelAsync(flow.Workflow, "order:42", "customer_request");

        Assert.Equal(WorkflowStatus.Cancelled, snapshot.Status);
        Assert.Equal("customer_request", snapshot.Code);
        Assert.Equal(["reserve"], flow.Journal);
        Assert.Equal("customer_request", Assert.Single(flow.Compensation("reserve").Contexts).Code);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Cancelled, stored.Status);
        Assert.Equal("customer_request", stored.Code);
        Assert.False(stored.IsStepInFlight);
        Assert.Equal(EngineRig.Start.AddMinutes(1), stored.Steps[0].CompensatedAt);

        // create 1; reserve in flight 2, done 3; charge in flight 4, waiting 5; cancelling 6; compensation 7; cancelled 8.
        Assert.Equal(8, stored.Revision);
    }

    /// <summary>A paused instance with a step left in flight is cancelled with the in-flight mark cleared.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Cancel_of_a_paused_instance_clears_the_in_flight_mark()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve");
        await rig.SeedAsync(flow.Workflow, WorkflowStatus.Paused, 1, inFlight: true);

        var snapshot = await rig.Engine.CancelAsync(flow.Workflow, "order:42", "customer_request");

        Assert.Equal(WorkflowStatus.Cancelled, snapshot.Status);
        var stored = await rig.StoredAsync();
        Assert.False(stored.IsStepInFlight);
        Assert.Equal(["reserve"], flow.Journal);
    }

    /// <summary>A cancel of a finished instance returns it unchanged and saves nothing.</summary>
    /// <param name="status">The stored status.</param>
    /// <param name="completedSteps">How many steps are completed.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(WorkflowStatus.Completed, 3)]
    [InlineData(WorkflowStatus.Failed, 1)]
    [InlineData(WorkflowStatus.Cancelled, 1)]
    public async Task Cancel_of_a_finished_instance_changes_nothing(WorkflowStatus status, int completedSteps)
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve", "charge", "ship");
        var seeded = await rig.SeedAsync(flow.Workflow, status, completedSteps);

        var snapshot = await rig.Engine.CancelAsync(flow.Workflow, "order:42", "customer_request");

        Assert.Equal(status, snapshot.Status);
        Assert.Equal(seeded.Code, snapshot.Code);
        Assert.Empty(flow.Journal);
        Assert.Equal(seeded, await rig.StoredAsync());
    }

    /// <summary>A failing instance is not cancelled; its walk continues through compensate.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Cancel_of_a_failing_instance_is_refused()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve");
        flow.Workflow.Step("ship").Then(StepResult.Failed("out_of_stock"));
        flow.Compensation("reserve").Throws = true;
        await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());
        var before = await rig.StoredAsync();

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.CancelAsync(flow.Workflow, "order:42", "customer_request"));

        Assert.Equal(FlowRefusals.NotResumable, refusal.Code);
        Assert.Equal(before, await rig.StoredAsync());
    }

    /// <summary>A cancel whose compensation throws leaves the instance cancelling; compensate then finishes it.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_cancel_whose_compensation_throws_stays_cancelling_until_compensate_finishes_it()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve");
        flow.Workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment"));
        flow.Compensation("reserve").Throws = true;
        await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());

        var stopped = await rig.Engine.CancelAsync(flow.Workflow, "order:42", "customer_request");

        Assert.Equal(WorkflowStatus.Cancelling, stopped.Status);
        Assert.Equal("customer_request", stopped.Code);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Cancelling, stored.Status);
        Assert.Null(stored.Steps[0].CompensatedAt);
        flow.Compensation("reserve").Throws = false;

        var finished = await rig.Engine.CompensateAsync(flow.Workflow, "order:42");

        Assert.Equal(WorkflowStatus.Cancelled, finished.Status);
        Assert.Equal("customer_request", finished.Code);
        Assert.Equal(["reserve", "reserve"], flow.Journal);
        Assert.NotNull((await rig.StoredAsync()).Steps[0].CompensatedAt);
    }

    /// <summary>A second cancel of an instance already cancelling continues the walk and keeps the stored reason code.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Cancelling_again_continues_the_walk_and_keeps_the_first_reason()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve", "charge");
        flow.Workflow.Step("ship").Then(StepResult.Waiting("awaiting_dispatch"));
        flow.Compensation("charge").Throws = true;
        await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());
        var stopped = await rig.Engine.CancelAsync(flow.Workflow, "order:42", "customer_request");
        Assert.Equal(WorkflowStatus.Cancelling, stopped.Status);
        flow.Compensation("charge").Throws = false;
        rig.Time.Advance(TimeSpan.FromMinutes(1));

        var snapshot = await rig.Engine.CancelAsync(flow.Workflow, "order:42", "duplicate_order");

        Assert.Equal(WorkflowStatus.Cancelled, snapshot.Status);
        Assert.Equal("customer_request", snapshot.Code);
        Assert.Equal(["charge", "charge", "reserve"], flow.Journal);
        Assert.Equal(["customer_request"], flow.Compensation("reserve").Contexts.Select(context => context.Code));
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Cancelled, stored.Status);
        Assert.Equal("customer_request", stored.Code);
        Assert.All(stored.Steps, step => Assert.NotNull(step.CompensatedAt));
    }
}
