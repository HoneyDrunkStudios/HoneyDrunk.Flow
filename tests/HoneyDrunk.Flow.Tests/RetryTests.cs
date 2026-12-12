using HoneyDrunk.Flow.Abstractions;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>A failed step is run again within its call's budget; the stored attempt counts every execution.</summary>
public sealed class RetryTests
{
    private static readonly StepRetry ThreeTimesTenSeconds = new(3, TimeSpan.FromSeconds(10));

    /// <summary>A failing step runs up to its attempts, waiting its delay on the engine's clock between executions.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_failed_step_is_run_again_after_its_delay_up_to_its_attempts()
    {
        var rig = new EngineRig();
        var workflow = new ScriptedWorkflow("order-fulfilment", 1, [new ScriptedStep("reserve"), new ScriptedStep("charge") { Retry = ThreeTimesTenSeconds }, new ScriptedStep("ship")]);
        var charge = workflow.Step("charge");
        var ranAt = new List<DateTimeOffset>();
        for (var i = 0; i < 3; i++)
        {
            charge.Then((_, _) =>
            {
                ranAt.Add(rig.Time.GetUtcNow());
                return Task.FromResult(StepResult.Failed("card_declined"));
            });
        }

        var call = rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        var advanced = 0;
        while (!call.IsCompleted)
        {
            if (charge.Contexts.Count > advanced)
            {
                advanced++;
                rig.Time.Advance(TimeSpan.FromSeconds(10));
            }
            else
            {
                await Task.Yield();
            }
        }

        var snapshot = await call;

        Assert.Equal(WorkflowStatus.Failed, snapshot.Status);
        Assert.Equal("card_declined", snapshot.Code);
        Assert.Equal([1, 2, 3], charge.Contexts.Select(context => context.Attempt));
        Assert.Equal([EngineRig.Start, EngineRig.Start.AddSeconds(10), EngineRig.Start.AddSeconds(20)], ranAt);
        Assert.Equal(EngineRig.Start.AddSeconds(20), rig.Time.GetUtcNow());
        Assert.Empty(workflow.Step("ship").Contexts);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Failed, stored.Status);
        Assert.Equal(3, stored.Attempt);
        Assert.False(stored.IsStepInFlight);
    }

    /// <summary>A step that throws is a failed step with the code <c>step_threw</c>, and is run again within its budget.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_step_that_throws_counts_as_failed_with_step_threw()
    {
        var rig = new EngineRig();
        var workflow = new ScriptedWorkflow("order-fulfilment", 1, [new ScriptedStep("reserve"), new ScriptedStep("charge") { Retry = new StepRetry(2, TimeSpan.Zero) }, new ScriptedStep("ship")]);
        workflow.Step("charge")
            .Then((_, _) => throw new InvalidOperationException("the card number 4111 was refused"))
            .Then((_, _) => throw new InvalidOperationException("the card number 4111 was refused"));

        var snapshot = await rig.Engine.StartAsync(workflow, EngineRig.StartOf());

        Assert.Equal(WorkflowStatus.Failed, snapshot.Status);
        Assert.Equal(FlowCodes.StepThrew, snapshot.Code);
        Assert.Equal(2, workflow.Step("charge").Contexts.Count);
        var stored = await rig.StoredAsync();
        Assert.Equal(FlowCodes.StepThrew, stored.Code);
        Assert.Equal(2, stored.Attempt);
        Assert.Equal(["reserve"], stored.Steps.Select(step => step.Name));
    }

    /// <summary>A resume starts a new budget of executions while the stored attempt keeps counting.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_resume_starts_a_new_retry_budget_and_keeps_counting_attempts()
    {
        var rig = new EngineRig();
        var workflow = new ScriptedWorkflow("order-fulfilment", 1, [new ScriptedStep("reserve"), new ScriptedStep("charge") { Retry = new StepRetry(2, TimeSpan.Zero) }, new ScriptedStep("ship")]);
        workflow.Step("charge")
            .Then(StepResult.Failed("card_declined"))
            .Then(StepResult.Waiting("awaiting_payment"))
            .Then(StepResult.Failed("card_declined"))
            .Then(StepResult.Failed("card_declined"));
        var waiting = await rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        Assert.Equal(WorkflowStatus.Waiting, waiting.Status);
        Assert.Equal(2, (await rig.StoredAsync()).Attempt);

        var snapshot = await rig.Engine.ResumeAsync(workflow, "order:42", new WorkflowSignal("payment_received"));

        Assert.Equal(WorkflowStatus.Failed, snapshot.Status);
        Assert.Equal([1, 2, 3, 4], workflow.Step("charge").Contexts.Select(context => context.Attempt));
        Assert.Equal(4, (await rig.StoredAsync()).Attempt);
    }

    /// <summary>A step that fails once and then completes lets the instance carry on, with the attempt back at zero.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_step_that_succeeds_on_its_second_try_carries_on()
    {
        var rig = new EngineRig();
        var workflow = new ScriptedWorkflow("order-fulfilment", 1, [new ScriptedStep("reserve"), new ScriptedStep("charge") { Retry = ThreeTimesTenSeconds }, new ScriptedStep("ship")]);
        workflow.Step("charge").Then(StepResult.Failed("card_declined")).Then(StepResult.Completed(EngineRig.Json("{\"paid\":true}")));

        var call = rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        while (!call.IsCompleted)
        {
            if (workflow.Step("charge").Contexts.Count == 1 && rig.Time.GetUtcNow() == EngineRig.Start)
            {
                rig.Time.Advance(TimeSpan.FromSeconds(10));
            }
            else
            {
                await Task.Yield();
            }
        }

        var snapshot = await call;

        Assert.Equal(WorkflowStatus.Completed, snapshot.Status);
        Assert.Equal([1, 2], workflow.Step("charge").Contexts.Select(context => context.Attempt));
        var ship = Assert.Single(workflow.Step("ship").Contexts);
        Assert.Equal(1, ship.Attempt);
        Assert.Equal("{\"paid\":true}", ship.Outputs["charge"]!.Value.GetRawText());
        var stored = await rig.StoredAsync();
        Assert.Equal(["reserve", "charge", "ship"], stored.Steps.Select(step => step.Name));
        Assert.Equal(0, stored.Attempt);
        Assert.Null(stored.Code);
    }

    /// <summary>The caller's cancellation during the retry delay propagates, saves nothing more and leaves the step in flight.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_cancellation_during_the_retry_delay_propagates_and_leaves_the_step_in_flight()
    {
        var rig = new EngineRig();
        var workflow = new ScriptedWorkflow("order-fulfilment", 1, [new ScriptedStep("reserve"), new ScriptedStep("charge") { Retry = ThreeTimesTenSeconds }, new ScriptedStep("ship")]);
        workflow.Step("charge").Then(StepResult.Failed("card_declined"));
        using var source = new CancellationTokenSource();
        var call = rig.Engine.StartAsync(workflow, EngineRig.StartOf(), source.Token);
        while (workflow.Step("charge").Contexts.Count == 0)
        {
            await Task.Yield();
        }

        var revision = (await rig.StoredAsync()).Revision;
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Running, stored.Status);
        Assert.True(stored.IsStepInFlight);
        Assert.Equal(1, stored.Attempt);
        Assert.Equal(revision, stored.Revision);
        Assert.Single(workflow.Step("charge").Contexts);
    }
}
