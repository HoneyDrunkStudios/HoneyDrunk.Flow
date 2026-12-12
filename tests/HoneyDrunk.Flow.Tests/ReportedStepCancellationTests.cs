using HoneyDrunk.Flow.Abstractions;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>
/// A step that has reported (completed, waiting, or failed with its retries used) is recorded even when the caller's
/// token is cancelled, and the call then still ends cancelled. Without that, a step that ignores its token would have
/// its side effect repeated by the next resume.
/// </summary>
public sealed class ReportedStepCancellationTests
{
    private static readonly WorkflowSignal Go = new("go", null);

    /// <summary>A completed step is stored with its output, the call throws, and the next resume runs the next step.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_step_that_reported_after_cancellation_is_recorded_and_the_call_still_cancels()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        using var source = new CancellationTokenSource();
        workflow.Step("charge").Then((_, _) =>
        {
            source.Cancel();
            return Task.FromResult(StepResult.Completed(EngineRig.Json("{\"paid\":2}")));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Engine.StartAsync(workflow, EngineRig.StartOf(), source.Token));

        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Running, stored.Status);
        Assert.False(stored.IsStepInFlight);
        Assert.Equal(["reserve", "charge"], stored.Steps.Select(step => step.Name));
        Assert.Equal("{\"paid\":2}", stored.Steps[1].Output!.Value.GetRawText());
        Assert.Equal(2, stored.CurrentStep);
        Assert.Equal("ship", stored.CurrentStepName);
        Assert.Empty(workflow.Step("ship").Contexts);

        var resumed = await rig.Engine.ResumeAsync(workflow, "order:42", Go);

        Assert.Equal(WorkflowStatus.Completed, resumed.Status);
        Assert.Single(workflow.Step("charge").Contexts);
        Assert.Single(workflow.Step("ship").Contexts);
    }

    /// <summary>The last step's completion is recorded too: the instance is stored Completed and the call throws.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_last_step_that_reported_after_cancellation_leaves_the_instance_completed()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Of("reserve");
        using var source = new CancellationTokenSource();
        workflow.Step("reserve").Then((_, _) =>
        {
            source.Cancel();
            return Task.FromResult(StepResult.Completed());
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Engine.StartAsync(workflow, EngineRig.StartOf(), source.Token));

        Assert.Equal(WorkflowStatus.Completed, (await rig.StoredAsync()).Status);
    }

    /// <summary>A step that returns waiting is stored Waiting with its code, and the call throws.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_waiting_step_that_reported_after_cancellation_is_stored_waiting_and_the_call_cancels()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        using var source = new CancellationTokenSource();
        workflow.Step("charge").Then((_, _) =>
        {
            source.Cancel();
            return Task.FromResult(StepResult.Waiting("awaiting_payment"));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Engine.StartAsync(workflow, EngineRig.StartOf(), source.Token));

        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Waiting, stored.Status);
        Assert.Equal("awaiting_payment", stored.Code);
        Assert.False(stored.IsStepInFlight);
        Assert.Equal("charge", stored.CurrentStepName);
    }

    /// <summary>A step that fails its last attempt is stored Failing with its code, and the call throws before the walk.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_failed_step_that_reported_after_cancellation_is_stored_failing_and_the_call_cancels()
    {
        var rig = new EngineRig();
        var flow = new CompensatingWorkflow("reserve");
        using var source = new CancellationTokenSource();
        flow.Workflow.Step("charge").Then((_, _) =>
        {
            source.Cancel();
            return Task.FromResult(StepResult.Failed("card_declined"));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Engine.StartAsync(flow.Workflow, EngineRig.StartOf(), source.Token));

        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Failing, stored.Status);
        Assert.Equal("card_declined", stored.Code);
        Assert.False(stored.IsStepInFlight);
        Assert.Empty(flow.Journal);

        var finished = await rig.Engine.CompensateAsync(flow.Workflow, "order:42");

        Assert.Equal(WorkflowStatus.Failed, finished.Status);
        Assert.Equal(["reserve"], flow.Journal);
    }
}
