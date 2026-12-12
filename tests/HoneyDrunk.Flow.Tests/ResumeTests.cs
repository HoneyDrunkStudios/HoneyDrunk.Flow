using HoneyDrunk.Flow.Abstractions;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>What <c>ResumeAsync</c> and <c>GetStatusAsync</c> do: resuming a rest, an interruption or a lost race, and the refusals.</summary>
public sealed class ResumeTests
{
    private static readonly WorkflowSignal PaymentReceived = new("payment_received", EngineRig.Json("{\"amount\":10}"));

    /// <summary>A resume runs the waiting step again with the signal, then the later steps without it.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_resume_runs_the_waiting_step_again_with_the_signal()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment"));
        await rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        rig.Time.Advance(TimeSpan.FromMinutes(5));

        var snapshot = await rig.Engine.ResumeAsync(workflow, "order:42", PaymentReceived);

        Assert.Equal(WorkflowStatus.Completed, snapshot.Status);
        Assert.Equal(EngineRig.Start.AddMinutes(5), snapshot.ModifiedAt);
        Assert.Single(workflow.Step("reserve").Contexts);
        var charge = workflow.Step("charge").Contexts;
        Assert.Equal(2, charge.Count);
        Assert.Null(charge[0].Signal);
        Assert.Equal(2, charge[1].Attempt);
        Assert.False(charge[1].WasInterrupted);
        Assert.Equal("payment_received", charge[1].Signal!.Name);
        Assert.Equal("{\"amount\":10}", charge[1].Signal!.Payload!.Value.GetRawText());
        var ship = Assert.Single(workflow.Step("ship").Contexts);
        Assert.Null(ship.Signal);
        Assert.False(ship.WasInterrupted);
        Assert.Equal(1, ship.Attempt);
        Assert.Equal(charge[1].ExecutionId, ship.CausationId);
        var stored = await rig.StoredAsync();
        Assert.Equal(["reserve", "charge", "ship"], stored.Steps.Select(step => step.Name));
        Assert.Null(stored.Code);
    }

    /// <summary>A step the engine left in flight (the caller cancelled) is run again and told it was interrupted.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_step_left_in_flight_is_told_it_was_interrupted()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        using var source = new CancellationTokenSource();
        workflow.Step("charge").Then((_, token) =>
        {
            source.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult(StepResult.Completed());
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Engine.StartAsync(workflow, EngineRig.StartOf(), source.Token));

        var snapshot = await rig.Engine.ResumeAsync(workflow, "order:42", PaymentReceived);

        Assert.Equal(WorkflowStatus.Completed, snapshot.Status);
        var charge = workflow.Step("charge").Contexts;
        Assert.Equal(2, charge.Count);
        Assert.True(charge[1].WasInterrupted);
        Assert.Equal(2, charge[1].Attempt);
        Assert.Equal("payment_received", charge[1].Signal!.Name);
        Assert.False(Assert.Single(workflow.Step("ship").Contexts).WasInterrupted);
    }

    /// <summary>A paused instance is resumed like a waiting one, and a step it left in flight is told so.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_resume_of_a_paused_instance_runs_its_step()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        await rig.SeedAsync(workflow, WorkflowStatus.Paused, 1, inFlight: true);

        var snapshot = await rig.Engine.ResumeAsync(workflow, "order:42", PaymentReceived);

        Assert.Equal(WorkflowStatus.Completed, snapshot.Status);
        Assert.Empty(workflow.Step("reserve").Contexts);
        var charge = Assert.Single(workflow.Step("charge").Contexts);
        Assert.True(charge.WasInterrupted);
        Assert.Equal(2, charge.Attempt);
        Assert.Equal(new string('0', 31) + "1", charge.CausationId);
    }

    /// <summary>A completed, failed or cancelled instance is returned as it is, with nothing run and nothing saved.</summary>
    /// <param name="status">The terminal status.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(WorkflowStatus.Completed)]
    [InlineData(WorkflowStatus.Failed)]
    [InlineData(WorkflowStatus.Cancelled)]
    public async Task A_resume_of_a_terminal_instance_changes_nothing(WorkflowStatus status)
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        var seeded = await rig.SeedAsync(workflow, status, status == WorkflowStatus.Completed ? 3 : 1);

        var snapshot = await rig.Engine.ResumeAsync(workflow, "order:42", PaymentReceived);

        Assert.Equal(status, snapshot.Status);
        Assert.Equal(seeded.CurrentStepName, snapshot.CurrentStep);
        Assert.Equal(seeded.Code, snapshot.Code);
        Assert.Equal(seeded.ModifiedAt, snapshot.ModifiedAt);
        Assert.Equal(1, (await rig.StoredAsync()).Revision);
        Assert.All(new[] { "reserve", "charge", "ship" }, name => Assert.Empty(workflow.Step(name).Contexts));
    }

    /// <summary>A resume of a completed instance that the engine itself completed changes nothing.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_resume_of_a_completed_instance_changes_nothing()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        var completed = await rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        var before = await rig.StoredAsync();
        rig.Time.Advance(TimeSpan.FromHours(1));

        var snapshot = await rig.Engine.ResumeAsync(workflow, "order:42", PaymentReceived);

        Assert.Equal(completed, snapshot);
        Assert.Equal(before.Revision, (await rig.StoredAsync()).Revision);
        Assert.Single(workflow.Step("ship").Contexts);
    }

    /// <summary>A failing or cancelling instance is not resumable.</summary>
    /// <param name="status">The status.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(WorkflowStatus.Failing)]
    [InlineData(WorkflowStatus.Cancelling)]
    public async Task A_resume_of_a_failing_or_cancelling_instance_is_refused(WorkflowStatus status)
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        await rig.SeedAsync(workflow, status, 1);

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.ResumeAsync(workflow, "order:42", PaymentReceived));

        Assert.Equal(FlowRefusals.NotResumable, refusal.Code);
        Assert.Empty(workflow.Step("charge").Contexts);
    }

    /// <summary>An id nothing was started under is refused as unknown.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_resume_of_an_unknown_id_is_refused()
    {
        var rig = new EngineRig();

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.ResumeAsync(ScriptedWorkflow.Usual(), "order:99", PaymentReceived));

        Assert.Equal(FlowRefusals.UnknownInstance, refusal.Code);
        Assert.Contains("order:99", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>The definition is checked before the instance is looked up.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_resume_under_an_invalid_definition_is_refused_before_the_lookup()
    {
        var rig = new EngineRig();

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.ResumeAsync(ScriptedWorkflow.Of(), "order:99", PaymentReceived));

        Assert.Equal(FlowRefusals.InvalidDefinition, refusal.Code);
    }

    /// <summary>Another version, another name or fewer steps than the stored position is a mismatch; nothing runs.</summary>
    /// <param name="change">Which change to make to the definition.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("another_version")]
    [InlineData("another_name")]
    [InlineData("fewer_steps_than_the_position")]
    public async Task A_resume_under_another_version_is_refused(string change)
    {
        var rig = new EngineRig();
        var original = ScriptedWorkflow.Usual();
        original.Step("ship").Then(StepResult.Waiting("awaiting_courier"));
        await rig.Engine.StartAsync(original, EngineRig.StartOf());
        var before = await rig.StoredAsync();
        var other = change switch
        {
            "another_version" => ScriptedWorkflow.Usual().Renamed("order-fulfilment", 2),
            "another_name" => ScriptedWorkflow.Usual().Renamed("order-dispatch", 1),
            "fewer_steps_than_the_position" => ScriptedWorkflow.Of("reserve"),
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.ResumeAsync(other, "order:42", PaymentReceived));

        Assert.Equal(FlowRefusals.DefinitionMismatch, refusal.Code);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Waiting, stored.Status);
        Assert.Equal(before.Revision, stored.Revision);
        Assert.All(other.Steps.OfType<ScriptedStep>(), step => Assert.Empty(step.Contexts));
    }

    /// <summary>A step renamed since the instance was saved is a mismatch, though the position still exists.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_resume_after_a_step_was_renamed_is_refused()
    {
        var rig = new EngineRig();
        var original = ScriptedWorkflow.Usual();
        original.Step("charge").Then(StepResult.Waiting("awaiting_payment"));
        await rig.Engine.StartAsync(original, EngineRig.StartOf());
        var renamed = ScriptedWorkflow.Of("reserve", "collect-payment", "ship");

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.ResumeAsync(renamed, "order:42", PaymentReceived));

        Assert.Equal(FlowRefusals.DefinitionMismatch, refusal.Code);
        Assert.Empty(renamed.Step("collect-payment").Contexts);
    }

    /// <summary>A stored instance whose completed steps do not number its position (more or fewer) is refused, never run.</summary>
    /// <param name="records">How many completed steps to leave on the stored instance, whose position is 1.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    public async Task A_resume_of_an_instance_whose_steps_do_not_match_its_position_is_refused(int records)
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        var seeded = await rig.SeedAsync(workflow, WorkflowStatus.Waiting, 1);
        var steps = workflow.Steps.Take(records).Select((step, index) => new StepRecord(step.Name, (index + 1).ToString("x32", System.Globalization.CultureInfo.InvariantCulture), null, EngineRig.Start, null)).ToArray();
        Assert.True(await rig.State.TrySaveAsync(seeded with { Steps = steps, Revision = 2 }, 1));

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.ResumeAsync(workflow, "order:42", PaymentReceived));

        Assert.Equal(FlowRefusals.DefinitionMismatch, refusal.Code);
        Assert.Empty(workflow.Step("charge").Contexts);
    }

    /// <summary>
    /// A second caller that resumes the same instance while the first call's step is running takes it over and finishes
    /// it (the step runs twice, the second time interrupted); the first call then loses its save at its next save and
    /// throws, and the stored instance is the second caller's result. The engine cannot tell a dead call from a live one.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_second_caller_that_overlaps_takes_the_instance_over_and_the_first_throws()
    {
        var rig = new EngineRig();
        var second = rig.NewEngine();
        var workflow = ScriptedWorkflow.Of("charge");
        workflow.Step("charge").Then(async (_, token) =>
        {
            var inner = await second.ResumeAsync(workflow, "order:42", PaymentReceived, token);
            Assert.Equal(WorkflowStatus.Completed, inner.Status);
            return StepResult.Completed();
        });

        var conflict = await Assert.ThrowsAsync<WorkflowConflictException>(() => rig.Engine.StartAsync(workflow, EngineRig.StartOf()));

        Assert.Contains("order:42", conflict.Message, StringComparison.Ordinal);
        var contexts = workflow.Step("charge").Contexts;
        Assert.Equal(2, contexts.Count);
        Assert.True(contexts[1].WasInterrupted);
        Assert.Equal(2, contexts[1].Attempt);
        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Completed, stored.Status);
        Assert.Equal(["charge"], stored.Steps.Select(step => step.Name));
        Assert.Equal(contexts[1].ExecutionId, Assert.Single(stored.Steps).ExecutionId);
        Assert.Equal(4, stored.Revision);
    }

    /// <summary>The status of an id nothing was started under is null.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Status_of_an_unknown_id_is_null()
    {
        var rig = new EngineRig();

        Assert.Null(await rig.Engine.GetStatusAsync("order:99"));
    }

    /// <summary>The status of a waiting instance names the step it rests on and its code, with no definition at hand.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Status_names_the_step_a_waiting_instance_rests_on()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment"));
        await rig.Engine.StartAsync(workflow, EngineRig.StartOf());

        var status = await rig.Engine.GetStatusAsync("order:42");

        Assert.NotNull(status);
        Assert.Equal(WorkflowStatus.Waiting, status.Status);
        Assert.Equal("charge", status.CurrentStep);
        Assert.Equal("awaiting_payment", status.Code);
    }
}
