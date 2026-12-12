using HoneyDrunk.Flow.Abstractions;
using System.Text.RegularExpressions;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>What <c>StartAsync</c> does: the run loop, waiting, the identities and the refusals.</summary>
public sealed partial class StartTests
{
    /// <summary>Three completed steps complete the instance, in order, with every position and identity at rest.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Three_completed_steps_complete_the_instance()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();

        var snapshot = await rig.Engine.StartAsync(workflow, EngineRig.StartOf());

        Assert.Equal(WorkflowStatus.Completed, snapshot.Status);
        Assert.Null(snapshot.CurrentStep);
        Assert.Null(snapshot.Code);
        Assert.Equal("order-fulfilment", snapshot.WorkflowName);
        Assert.Equal(EngineRig.Start, snapshot.ModifiedAt);

        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Completed, stored.Status);
        Assert.Equal(["reserve", "charge", "ship"], stored.Steps.Select(step => step.Name));
        Assert.Equal(3, stored.CurrentStep);
        Assert.Null(stored.CurrentStepName);
        Assert.Null(stored.Code);
        Assert.Equal(0, stored.Attempt);
        Assert.False(stored.IsStepInFlight);
        Assert.Equal(7, stored.Revision);
        Assert.All(stored.Steps, step => Assert.Null(step.CompensatedAt));
    }

    /// <summary>A step sees the start's input and the outputs of the steps before it, keyed by name.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Each_step_sees_the_input_and_the_outputs_before_it()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        workflow.Step("reserve").Then(StepResult.Completed(EngineRig.Json("{\"hold\":1}")));
        workflow.Step("charge").Then(StepResult.Completed(EngineRig.Json("{\"paid\":2}")));

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf(input: EngineRig.Json("{\"order\":42}")));

        var reserve = Assert.Single(workflow.Step("reserve").Contexts);
        var charge = Assert.Single(workflow.Step("charge").Contexts);
        var ship = Assert.Single(workflow.Step("ship").Contexts);
        Assert.Equal("{\"order\":42}", reserve.Input!.Value.GetRawText());
        Assert.Equal("{\"order\":42}", ship.Input!.Value.GetRawText());
        Assert.Empty(reserve.Outputs);
        Assert.Equal(["reserve"], charge.Outputs.Keys);
        Assert.Equal("{\"hold\":1}", charge.Outputs["reserve"]!.Value.GetRawText());
        Assert.Equal(["reserve", "charge"], ship.Outputs.Keys.Order(StringComparer.Ordinal).Reverse());
        Assert.Equal("{\"paid\":2}", ship.Outputs["charge"]!.Value.GetRawText());
        Assert.Equal("order:42", ship.InstanceId);
        Assert.Equal("order-fulfilment", ship.WorkflowName);
        Assert.Equal("ship", ship.StepName);
    }

    /// <summary>The stored instance already says the step is in flight, with its first attempt, while the step runs.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_step_is_marked_in_flight_before_it_runs()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        WorkflowInstance? seen = null;
        workflow.Step("reserve").Then(async (_, token) =>
        {
            seen = await rig.State.FindAsync("order:42", token);
            return StepResult.Completed();
        });

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf());

        Assert.NotNull(seen);
        Assert.True(seen.IsStepInFlight);
        Assert.Equal(1, seen.Attempt);
        Assert.Equal(WorkflowStatus.Running, seen.Status);
        Assert.Equal(0, seen.CurrentStep);
        Assert.Equal("reserve", seen.CurrentStepName);
        Assert.Empty(seen.Steps);
        Assert.Equal(2, seen.Revision);
    }

    /// <summary>A waiting step rests the instance with its code; the steps after it do not run.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_waiting_step_rests_the_instance_with_its_code()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment"));

        var snapshot = await rig.Engine.StartAsync(workflow, EngineRig.StartOf());

        Assert.Equal(WorkflowStatus.Waiting, snapshot.Status);
        Assert.Equal("charge", snapshot.CurrentStep);
        Assert.Equal("awaiting_payment", snapshot.Code);
        Assert.Empty(workflow.Step("ship").Contexts);

        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Waiting, stored.Status);
        Assert.Equal("awaiting_payment", stored.Code);
        Assert.Equal(1, stored.CurrentStep);
        Assert.Equal("charge", stored.CurrentStepName);
        Assert.Equal(1, stored.Attempt);
        Assert.False(stored.IsStepInFlight);
        Assert.Equal(["reserve"], stored.Steps.Select(step => step.Name));
    }

    /// <summary>A start for an id that exists runs nothing and returns that instance's snapshot, whatever the new start says.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Starting_an_existing_id_runs_nothing_and_returns_its_snapshot()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();
        workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment"));
        var first = await rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        rig.Time.Advance(TimeSpan.FromMinutes(5));

        var second = await rig.Engine.StartAsync(workflow, EngineRig.StartOf(input: EngineRig.Json("{\"other\":true}")));

        Assert.Equal(first, second);
        Assert.Single(workflow.Step("reserve").Contexts);
        Assert.Single(workflow.Step("charge").Contexts);
        Assert.Equal(5, (await rig.StoredAsync()).Revision);
    }

    /// <summary>The first step's causation is the start's; each later step's is the execution id of the step before it; every step has the start's correlation.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Causation_chains_step_to_step()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf(causationId: "cause-1"));

        var reserve = Assert.Single(workflow.Step("reserve").Contexts);
        var charge = Assert.Single(workflow.Step("charge").Contexts);
        var ship = Assert.Single(workflow.Step("ship").Contexts);
        Assert.Equal("cause-1", reserve.CausationId);
        Assert.Equal(reserve.ExecutionId, charge.CausationId);
        Assert.Equal(charge.ExecutionId, ship.CausationId);
        Assert.All(new[] { reserve, charge, ship }, context => Assert.Equal("corr-1", context.CorrelationId));
    }

    /// <summary>A start that names no causation gives its first step none.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_start_without_causation_gives_the_first_step_none()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf(causationId: null));

        Assert.Null(Assert.Single(workflow.Step("reserve").Contexts).CausationId);
        Assert.NotNull(Assert.Single(workflow.Step("charge").Contexts).CausationId);
    }

    /// <summary>An execution id is a version 7 GUID as 32 lower-case hexadecimal digits, new for every execution, and the stored record carries the same id.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Execution_ids_are_32_lower_case_hex_digits_and_differ()
    {
        var rig = new EngineRig();
        var workflow = ScriptedWorkflow.Usual();

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf());

        var contexts = new[] { "reserve", "charge", "ship" }.Select(name => Assert.Single(workflow.Step(name).Contexts)).ToArray();
        Assert.All(contexts, context =>
        {
            Assert.Matches(ExecutionIdPattern(), context.ExecutionId);
            Assert.Equal(7, Guid.Parse(context.ExecutionId).Version);
        });
        Assert.Equal(3, contexts.Select(context => context.ExecutionId).Distinct(StringComparer.Ordinal).Count());
        var stored = await rig.StoredAsync();
        Assert.Equal(contexts.Select(context => context.ExecutionId), stored.Steps.Select(step => step.ExecutionId));
    }

    /// <summary>A definition outside the limits is refused before anything is stored or run.</summary>
    /// <param name="defect">Which defect to build.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("no_step")]
    [InlineData("thirty_three_steps")]
    [InlineData("duplicate_step_name")]
    [InlineData("version_zero")]
    [InlineData("capital_step_name")]
    [InlineData("capital_workflow_name")]
    public async Task An_invalid_definition_is_refused(string defect)
    {
        var rig = new EngineRig();
        var workflow = defect switch
        {
            "no_step" => ScriptedWorkflow.Of(),
            "thirty_three_steps" => ScriptedWorkflow.Of([.. Enumerable.Range(0, 33).Select(index => "step" + index.ToString(System.Globalization.CultureInfo.InvariantCulture))]),
            "duplicate_step_name" => ScriptedWorkflow.Of("reserve", "charge", "reserve"),
            "version_zero" => ScriptedWorkflow.Usual().Renamed("order-fulfilment", 0),
            "capital_step_name" => ScriptedWorkflow.Of("reserve", "Charge"),
            "capital_workflow_name" => ScriptedWorkflow.Usual().Renamed("Order-Fulfilment", 1),
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };

        var refusal = await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.StartAsync(workflow, EngineRig.StartOf()));

        Assert.Equal(FlowRefusals.InvalidDefinition, refusal.Code);
        Assert.Contains(FlowRefusals.InvalidDefinition, refusal.Message, StringComparison.Ordinal);
        Assert.Null(await rig.State.FindAsync("order:42"));
    }

    /// <summary>A step that throws the caller's cancellation propagates it; nothing more is saved, so the step stays in flight.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_callers_cancellation_propagates_and_leaves_the_step_in_flight()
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

        var stored = await rig.StoredAsync();
        Assert.Equal(WorkflowStatus.Running, stored.Status);
        Assert.True(stored.IsStepInFlight);
        Assert.Equal(1, stored.CurrentStep);
        Assert.Equal("charge", stored.CurrentStepName);
        Assert.Equal(1, stored.Attempt);
        Assert.Equal(["reserve"], stored.Steps.Select(step => step.Name));
    }

    [GeneratedRegex(@"\A[0-9a-f]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExecutionIdPattern();
}
