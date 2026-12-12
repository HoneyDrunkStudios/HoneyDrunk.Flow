using HoneyDrunk.Flow.Abstractions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>The engine logs one debug line per call on every exit path, and warns only for a spent retry budget and a throwing compensation.</summary>
public sealed class LogTests
{
    /// <summary>A success, a refusal, a conflict and a cancellation each log exactly one engine line at debug, with the outcome.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Every_exit_path_of_an_engine_call_logs_one_debug_line()
    {
        using var rig = new ObservedRig();
        var workflow = ScriptedWorkflow.Usual();
        workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment"));

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        Assert.Single(Operations(rig), entry => entry.Message.Contains("outcome success", StringComparison.Ordinal) && entry.Message.Contains("status Waiting", StringComparison.Ordinal));

        await Assert.ThrowsAsync<WorkflowRefusedException>(() => rig.Engine.ResumeAsync(workflow, "order:404", new WorkflowSignal("payment_received")));
        var refused = Operations(rig)[^1];
        Assert.Equal(LogLevel.Debug, refused.Level);
        Assert.Contains("outcome error after WorkflowRefusedException", refused.Message, StringComparison.Ordinal);

        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Engine.PauseAsync("order:42", "customer_request", source.Token));
        var cancelled = Operations(rig)[^1];
        Assert.Equal(LogLevel.Debug, cancelled.Level);
        Assert.Contains("outcome cancelled", cancelled.Message, StringComparison.Ordinal);

        Assert.Equal(3, Operations(rig).Count);
        Assert.All(rig.Logs.Entries, entry => Assert.True(entry.Level <= LogLevel.Warning));
        Assert.All(rig.Logs.Entries, entry => Assert.Null(entry.Exception));
    }

    /// <summary>A lost compare-and-set logs one failed-call line naming the conflict's type.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_conflict_logs_one_debug_line()
    {
        var rig = new EngineRig();
        using var logs = new ListLogger();
        var engine = new WorkflowEngine(rig.State, rig.Time, new RecordingTelemetryActivityFactory(), new Logger<WorkflowEngine>(logs));
        var workflow = ScriptedWorkflow.Usual();
        workflow.Step("charge").Then(async (_, token) =>
        {
            var current = await rig.StoredAsync();
            Assert.True(await rig.State.TrySaveAsync(current with { Revision = current.Revision + 1 }, current.Revision, token));
            return StepResult.Completed();
        });

        await Assert.ThrowsAsync<WorkflowConflictException>(() => engine.StartAsync(workflow, EngineRig.StartOf()));

        var line = Assert.Single(logs.Entries, entry => entry.EventId == 3);
        Assert.Equal(LogLevel.Debug, line.Level);
        Assert.Contains("WorkflowConflictException", line.Message, StringComparison.Ordinal);
    }

    /// <summary>A step that fails its budget and a compensation that throws each log a warning by exception type name, and each execution and compensation logs a debug line.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_spent_budget_and_a_throwing_compensation_log_warnings()
    {
        using var rig = new ObservedRig();
        var compensating = new CompensatingWorkflow("reserve");
        compensating.Compensation("reserve").Throws = true;
        var workflow = new ScriptedWorkflow(
            "order-fulfilment",
            1,
            compensating.Workflow.Steps.Select(step => step.Name == "charge" ? new ScriptedStep("charge") { Retry = new StepRetry(2, TimeSpan.Zero) } : step));
        workflow.Step("charge").Then((_, _) => throw new InvalidOperationException("private text")).Then(StepResult.Failed("card_declined"));

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf());

        var warnings = rig.Logs.Entries.Where(entry => entry.Level == LogLevel.Warning).ToArray();
        Assert.Equal([5, 7], warnings.Select(entry => entry.EventId));
        Assert.Contains("card_declined", warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException", warnings[1].Message, StringComparison.Ordinal);
        Assert.Equal(3, rig.Logs.Entries.Count(entry => entry.EventId == 4));
        Assert.Single(rig.Logs.Entries, entry => entry.EventId == 6);
        Assert.DoesNotContain(rig.Logs.Entries, entry => entry.Message.Contains("private text", StringComparison.Ordinal));
    }

    private static IReadOnlyList<ListLogger.Entry> Operations(ObservedRig rig) =>
        [.. rig.Logs.Entries.Where(entry => entry.EventId is 1 or 2 or 3)];
}
