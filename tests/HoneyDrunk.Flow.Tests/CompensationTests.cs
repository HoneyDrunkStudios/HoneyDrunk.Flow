using HoneyDrunk.Flow.Abstractions;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>The failure path and the compensation walk: reverse order, one save per compensated step, and where a throwing compensation stops.</summary>
public sealed class CompensationTests
{
    /// <summary>A failed step ends the instance Failed after every completed step with a compensation was compensated, last first.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_failure_compensates_completed_steps_in_reverse_order_then_fails()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve", "charge", "ship");
        flow.Workflow.Step("ship").Then(StepResult.Failed("out_of_stock"));

        var snapshot = await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());

        Assert.Equal(WorkflowStatus.Failed, snapshot.Status);
        Assert.Equal("out_of_stock", snapshot.Code);
        Assert.Equal(["charge", "reserve"], flow.Journal);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Failed, stored.Status);
        Assert.Equal("out_of_stock", stored.Code);
        Assert.False(stored.IsStepInFlight);
        Assert.Equal(["reserve", "charge"], stored.Steps.Select(step => step.Name));
        Assert.All(stored.Steps, step => Assert.Equal(EngineRig.Start, step.CompensatedAt));

        // create 1; reserve in flight 2, done 3; charge in flight 4, done 5; ship in flight 6; failing 7;
        // one save for each of the two compensations 8 and 9; failed 10.
        Assert.Equal(10, stored.Revision);
    }

    /// <summary>The compensation of a step is stamped from the engine's clock.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_compensation_is_stamped_when_it_ran()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve");
        flow.Workflow.Step("charge").Then(StepResult.Failed("card_declined"));
        flow.Workflow.Step("reserve").Then((_, _) =>
        {
            rig.Time.Advance(TimeSpan.FromMinutes(1));
            return Task.FromResult(StepResult.Completed());
        });

        await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());

        var record = Assert.Single((await rig.StoredAsync()).Steps);
        Assert.Equal(EngineRig.Start.AddMinutes(1), record.CompletedAt);
        Assert.Equal(EngineRig.Start.AddMinutes(1), record.CompensatedAt);
    }

    /// <summary>A completed step with no compensation is skipped; its record is left as it is.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_step_without_a_compensation_is_passed_over()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve");
        flow.Workflow.Step("ship").Then(StepResult.Failed("out_of_stock"));

        var snapshot = await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());

        Assert.Equal(WorkflowStatus.Failed, snapshot.Status);
        Assert.Equal(["reserve"], flow.Journal);
        var stored = await rig.StoredAsync();
        Assert.NotNull(stored.Steps[0].CompensatedAt);
        Assert.Equal("charge", stored.Steps[1].Name);
        Assert.Null(stored.Steps[1].CompensatedAt);
    }

    /// <summary>A compensation is called with the output its step stored and the failure's code; the failing step is not compensated.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_compensation_sees_its_steps_output_and_the_failure_code()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve", "charge");
        flow.Workflow.Step("reserve").Then(StepResult.Completed(EngineRig.Json("{\"sku\":\"a1\"}")));
        flow.Workflow.Step("charge").Then(StepResult.Failed("card_declined"));

        await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());

        var context = Assert.Single(flow.Compensation("reserve").Contexts);
        Assert.Equal("reserve", context.StepName);
        Assert.Equal("order:42", context.InstanceId);
        Assert.Equal("order-fulfilment", context.WorkflowName);
        Assert.Equal("{\"sku\":\"a1\"}", context.Output!.Value.GetRawText());
        Assert.Equal("card_declined", context.Code);
        Assert.Equal("corr-1", context.CorrelationId);
        Assert.Equal(flow.Workflow.Step("reserve").Contexts[0].ExecutionId, context.CausationId);
        Assert.Empty(flow.Compensation("charge").Contexts);
    }

    /// <summary>A compensation that throws ends the walk with nothing more saved; the engine call returns the failing snapshot.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_compensation_that_throws_stops_the_walk_and_leaves_the_instance_failing()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve", "charge");
        flow.Workflow.Step("ship").Then(StepResult.Failed("out_of_stock"));
        flow.Compensation("charge").Throws = true;

        var snapshot = await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());

        Assert.Equal(WorkflowStatus.Failing, snapshot.Status);
        Assert.Equal("out_of_stock", snapshot.Code);
        Assert.Equal(["charge"], flow.Journal);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Failing, stored.Status);
        Assert.Equal("out_of_stock", stored.Code);
        Assert.All(stored.Steps, step => Assert.Null(step.CompensatedAt));
        Assert.Equal(7, stored.Revision);
    }

    /// <summary>A walk that stopped continues with the steps not yet compensated; none runs twice.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Compensate_continues_where_the_walk_stopped_and_runs_none_twice()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve", "charge");
        flow.Workflow.Step("ship").Then(StepResult.Failed("out_of_stock"));
        flow.Compensation("reserve").Throws = true;
        var stopped = await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());
        Assert.Equal(WorkflowStatus.Failing, stopped.Status);
        Assert.Equal(["charge", "reserve"], flow.Journal);
        flow.Compensation("reserve").Throws = false;
        rig.Time.Advance(TimeSpan.FromMinutes(2));

        var snapshot = await rig.Engine.CompensateAsync(flow.Workflow, "order:42");

        Assert.Equal(WorkflowStatus.Failed, snapshot.Status);
        Assert.Equal("out_of_stock", snapshot.Code);
        Assert.Equal(["charge", "reserve", "reserve"], flow.Journal);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Failed, stored.Status);
        Assert.Equal(EngineRig.Start, stored.Steps[1].CompensatedAt);
        Assert.Equal(EngineRig.Start.AddMinutes(2), stored.Steps[0].CompensatedAt);

        var again = await rig.Engine.CompensateAsync(flow.Workflow, "order:42");
        Assert.Equal(WorkflowStatus.Failed, again.Status);
        Assert.Equal(["charge", "reserve", "reserve"], flow.Journal);
    }

    /// <summary>Compensate on an instance that is not failing or cancelling returns it unchanged and saves nothing.</summary>
    /// <param name="status">The stored status.</param>
    /// <param name="completedSteps">How many steps are completed.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(WorkflowStatus.Running, 1)]
    [InlineData(WorkflowStatus.Waiting, 1)]
    [InlineData(WorkflowStatus.Paused, 1)]
    [InlineData(WorkflowStatus.Completed, 3)]
    [InlineData(WorkflowStatus.Failed, 2)]
    [InlineData(WorkflowStatus.Cancelled, 2)]
    public async Task Compensate_on_a_resting_or_finished_instance_changes_nothing(WorkflowStatus status, int completedSteps)
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve", "charge", "ship");
        var seeded = await rig.SeedAsync(flow.Workflow, status, completedSteps);

        var snapshot = await rig.Engine.CompensateAsync(flow.Workflow, "order:42");

        Assert.Equal(status, snapshot.Status);
        Assert.Equal(seeded.ModifiedAt, snapshot.ModifiedAt);
        Assert.Empty(flow.Journal);
        Assert.Equal(seeded, await rig.StoredAsync());
    }

    /// <summary>An instance whose walk stopped cannot be resumed; only compensate continues it.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_resume_while_failing_is_refused()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve");
        flow.Workflow.Step("ship").Then(StepResult.Failed("out_of_stock"));
        flow.Compensation("reserve").Throws = true;
        await rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf());
        var before = await rig.StoredAsync();

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.ResumeAsync(flow.Workflow, "order:42", new WorkflowSignal("payment_received")));

        Assert.Equal(FlowRefusals.NotResumable, refusal.Code);
        Assert.Equal(before, await rig.StoredAsync());
    }

    /// <summary>Compensate of an unknown instance is refused as resume is.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Compensate_of_an_unknown_instance_is_refused()
    {
        var rig = new EngineRig();

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.CompensateAsync(ScriptedWorkflow.Usual(), "order:42"));

        Assert.Equal(FlowRefusals.UnknownInstance, refusal.Code);
    }

    /// <summary>Running another step's compensation is worse than refusing: a renamed completed step refuses the walk and runs nothing.</summary>
    /// <param name="operation">The engine operation that would walk.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("compensate")]
    [InlineData("cancel")]
    public async Task A_walk_under_a_definition_whose_completed_step_was_renamed_is_refused(string operation)
    {
        var rig = new EngineRig();
        var original = new CompensatingWorkflow("reserve", "charge");
        original.Workflow.Step(operation == "cancel" ? "charge" : "ship").Then(operation == "cancel" ? StepResult.Waiting("awaiting_payment") : StepResult.Failed("out_of_stock"));
        original.Compensation("charge").Throws = operation == "compensate";
        await rig.Engine.StartAsync(original.Workflow, EngineRig.StartOf());
        var before = await rig.StoredAsync();
        original.Journal.Clear();
        var renamed = new CompensatingWorkflow("reserve", "charge");
        var other = original.Workflow.WithSteps([new ScriptedStep("reserve-stock") { Compensation = renamed.Compensation("reserve") }, .. original.Workflow.Steps.Skip(1)]);

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => operation == "cancel"
            ? rig.Engine.CancelAsync(other, "order:42", "customer_request")
            : rig.Engine.CompensateAsync(other, "order:42"));

        Assert.Equal(FlowRefusals.DefinitionMismatch, refusal.Code);
        Assert.Empty(original.Journal);
        Assert.Empty(renamed.Journal);
        Assert.Equal(before, await rig.StoredAsync());
    }
}
