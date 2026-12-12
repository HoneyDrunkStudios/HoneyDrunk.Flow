using HoneyDrunk.Flow.Abstractions;
using System.Text.Json;
using Xunit;
using static HoneyDrunk.Flow.Providers.Contract.TestInstances;

namespace HoneyDrunk.Flow.Providers.Contract;

/// <summary>
/// The behavior every <see cref="IWorkflowState"/> provider must show. The in-memory provider is the reference:
/// a provider passes when it gives the same answers. Each test makes its own state.
/// </summary>
public abstract class WorkflowStateContract
{
    /// <summary>An instance made, created and found again carries every member.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_created_instance_is_found_as_stored()
    {
        var state = this.CreateState();
        var steps = new[]
        {
            Step("reserve", Json("""{"sku":"A-1","count":2}"""), compensated: true),
            Step("charge", null),
        };
        var withInput = Instance("order:1", input: Json("""{"customer":"c-9","lines":[1,2]}"""), steps: steps);
        var withoutInput = Instance("order:2", input: null);

        Assert.True(await state.TryCreateAsync(withInput));
        Assert.True(await state.TryCreateAsync(withoutInput));

        AssertSame(withInput, await state.FindAsync("order:1"));
        AssertSame(withoutInput, await state.FindAsync("order:2"));
    }

    /// <summary>A second create of an id is refused and the first stays.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Creating_an_id_twice_is_refused_and_keeps_the_first()
    {
        var state = this.CreateState();
        var first = Instance(input: Json("""{"n":1}"""));
        var second = Instance(input: Json("""{"n":2}"""), workflowName: "other-flow");

        Assert.True(await state.TryCreateAsync(first));
        Assert.False(await state.TryCreateAsync(second));

        AssertSame(first, await state.FindAsync("order:42"));
    }

    /// <summary>A save at the stored revision replaces the instance.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_save_at_the_stored_revision_replaces_the_instance_and_adds_one()
    {
        var state = this.CreateState();
        await state.TryCreateAsync(Instance());
        var next = Instance(revision: 2, status: WorkflowStatus.Waiting, steps: [Step("reserve", Json("""{"ok":true}"""))], modifiedAt: Created.AddMinutes(5));

        Assert.True(await state.TrySaveAsync(next, 1));

        var found = await state.FindAsync("order:42");
        AssertSame(next, found);
        Assert.Equal(2, found!.Revision);
        Assert.True(await state.TrySaveAsync(Instance(revision: 3), 2));
    }

    /// <summary>A save at a revision that is no longer stored changes nothing.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_save_at_a_stale_revision_is_refused()
    {
        var state = this.CreateState();
        await state.TryCreateAsync(Instance());
        var current = Instance(revision: 2, status: WorkflowStatus.Waiting);
        await state.TrySaveAsync(current, 1);

        var stale = Instance(revision: 2, status: WorkflowStatus.Paused);

        Assert.False(await state.TrySaveAsync(stale, 1));
        AssertSame(current, await state.FindAsync("order:42"));
    }

    /// <summary>A save of an id never created answers false.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_save_of_an_unknown_id_is_refused()
    {
        var state = this.CreateState();

        Assert.False(await state.TrySaveAsync(Instance(revision: 2), 1));
        Assert.Null(await state.FindAsync("order:42"));
    }

    /// <summary>A save may not change the workflow name, version or creation instant.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_save_may_not_change_the_workflow_or_the_creation_instant()
    {
        var state = this.CreateState();
        var original = Instance();
        await state.TryCreateAsync(original);

        await Assert.ThrowsAsync<ArgumentException>(() => state.TrySaveAsync(Instance(revision: 2, workflowName: "other-flow"), 1));
        await Assert.ThrowsAsync<ArgumentException>(() => state.TrySaveAsync(Instance(revision: 2, workflowVersion: 2), 1));
        await Assert.ThrowsAsync<ArgumentException>(() => state.TrySaveAsync(Instance(revision: 2, createdAt: Created.AddHours(1)), 1));

        AssertSame(original, await state.FindAsync("order:42"));
    }

    /// <summary>A create must be at revision 1 and a save must carry the expected revision plus one.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Revisions_that_do_not_follow_the_call_are_refused()
    {
        var state = this.CreateState();

        await Assert.ThrowsAsync<ArgumentException>(() => state.TryCreateAsync(Instance(revision: 2)));
        await state.TryCreateAsync(Instance());
        await Assert.ThrowsAsync<ArgumentException>(() => state.TrySaveAsync(Instance(revision: 3), 1));
        await Assert.ThrowsAsync<ArgumentException>(() => state.TrySaveAsync(Instance(revision: 1), 1));
    }

    /// <summary>A modification time before the creation time is stored as the creation time.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_modification_time_before_the_creation_time_is_held_at_the_creation_time()
    {
        var state = this.CreateState();

        await state.TryCreateAsync(Instance("order:1", modifiedAt: Created.AddMinutes(-5)));
        await state.TryCreateAsync(Instance("order:2"));
        await state.TrySaveAsync(Instance("order:2", revision: 2, modifiedAt: Created.AddMinutes(-5)), 1);

        Assert.Equal(Created, (await state.FindAsync("order:1"))!.ModifiedAt);
        Assert.Equal(Created, (await state.FindAsync("order:2"))!.ModifiedAt);
    }

    /// <summary>A delete answers true once.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Delete_removes_the_instance_once()
    {
        var state = this.CreateState();
        await state.TryCreateAsync(Instance());

        Assert.True(await state.DeleteAsync("order:42"));
        Assert.False(await state.DeleteAsync("order:42"));
        Assert.Null(await state.FindAsync("order:42"));
    }

    /// <summary>Ids match character for character.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Ids_match_exactly()
    {
        var state = this.CreateState();
        await state.TryCreateAsync(Instance("order:1", input: Json("""{"n":1}""")));
        await state.TryCreateAsync(Instance("order:10", input: Json("""{"n":10}""")));

        Assert.Equal("""{"n":1}""", (await state.FindAsync("order:1"))!.Input!.Value.GetRawText());
        Assert.Equal("""{"n":10}""", (await state.FindAsync("order:10"))!.Input!.Value.GetRawText());
        Assert.Null(await state.FindAsync("ORDER:1"));
        Assert.Null(await state.FindAsync("order:1 "));
        Assert.False(await state.DeleteAsync("ORDER:1"));
    }

    /// <summary>Twenty saves racing at one revision let one through.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Twenty_concurrent_saves_at_one_revision_let_exactly_one_through()
    {
        var state = this.CreateState();
        await state.TryCreateAsync(Instance());
        const int writers = 20;
        using var barrier = new Barrier(writers);

        // Each writer owns a dedicated thread and waits at the barrier, so all twenty calls start together;
        // after the release the save itself is awaited, never blocked on.
        var saves = Enumerable.Range(0, writers)
            .Select(index => Task.Factory.StartNew(
                () =>
                {
                    Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30)));
                    return state.TrySaveAsync(Instance(revision: 2, status: WorkflowStatus.Waiting, input: Json($$"""{"writer":{{index}}}""")), 1);
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).Unwrap())
            .ToArray();
        var results = await Task.WhenAll(saves);

        Assert.Single(results, won => won);
        Assert.Equal(2, (await state.FindAsync("order:42"))!.Revision);
    }

    /// <summary>Makes the state under test; each test makes its own.</summary>
    /// <returns>An empty state.</returns>
    protected abstract IWorkflowState CreateState();

    private static void AssertSame(WorkflowInstance expected, WorkflowInstance? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.InstanceId, actual.InstanceId);
        Assert.Equal(expected.WorkflowName, actual.WorkflowName);
        Assert.Equal(expected.WorkflowVersion, actual.WorkflowVersion);
        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.CurrentStep, actual.CurrentStep);
        Assert.Equal(expected.CurrentStepName, actual.CurrentStepName);
        Assert.Equal(expected.Attempt, actual.Attempt);
        Assert.Equal(expected.IsStepInFlight, actual.IsStepInFlight);
        Assert.Equal(expected.Code, actual.Code);
        AssertSameJson(expected.Input, actual.Input);
        Assert.Equal(expected.CorrelationId, actual.CorrelationId);
        Assert.Equal(expected.CausationId, actual.CausationId);
        Assert.Equal(expected.CreatedAt, actual.CreatedAt);
        Assert.Equal(expected.ModifiedAt, actual.ModifiedAt);
        Assert.Equal(expected.Revision, actual.Revision);
        Assert.Equal(expected.Steps.Count, actual.Steps.Count);
        for (var index = 0; index < expected.Steps.Count; index++)
        {
            var want = expected.Steps[index];
            var got = actual.Steps[index];
            Assert.Equal(want.Name, got.Name);
            Assert.Equal(want.ExecutionId, got.ExecutionId);
            AssertSameJson(want.Output, got.Output);
            Assert.Equal(want.CompletedAt, got.CompletedAt);
            Assert.Equal(want.CompensatedAt, got.CompensatedAt);
        }
    }

    private static void AssertSameJson(JsonElement? expected, JsonElement? actual)
    {
        Assert.Equal(expected.HasValue, actual.HasValue);
        if (expected.HasValue)
        {
            Assert.Equal(expected.Value.GetRawText(), actual!.Value.GetRawText());
        }
    }
}
