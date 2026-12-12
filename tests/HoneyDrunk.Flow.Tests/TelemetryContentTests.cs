using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.InMemory;
using Microsoft.Extensions.Logging;
using System.Globalization;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>What the engine puts in activities and log lines: metadata only, never a payload (ADR-0024 D10).</summary>
public sealed class TelemetryContentTests
{
    private const string Sentinel = "FLOW-SENTINEL-41c7";

    private static readonly string[] ActivityNames = ["flow.workflow", "flow.step", "flow.compensation", "flow.state"];

    /// <summary>
    /// A run with the sentinel in the input, every output, a signal payload and the message of a throwing step and a
    /// throwing compensation, through every engine call with the logger at Trace: no activity name, tag, log line or
    /// message of an exception the engine threw holds it, and only the ten pinned tag names are used.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task No_payload_reaches_an_activity_a_log_line_or_an_exception()
    {
        using var rig = new ObservedRig();
        var payload = EngineRig.Json("{\"note\":\"" + Sentinel + "\"}");
        var thrown = new List<Exception>();
        var charged = new SentinelCompensation(Sentinel) { Throws = true };
        var workflow = new ScriptedWorkflow(
            "order-fulfilment",
            1,
            [
                new ScriptedStep("reserve") { Compensation = new SentinelCompensation(Sentinel) },
                new ScriptedStep("charge") { Compensation = charged },
                new ScriptedStep("ship") { Retry = new StepRetry(2, TimeSpan.Zero) },
            ]);
        workflow.Step("reserve").Then(StepResult.Completed(payload));
        workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment")).Then(StepResult.Completed(payload));
        workflow.Step("ship")
            .Then((_, _) => throw new InvalidOperationException(Sentinel))
            .Then((_, _) => throw new InvalidOperationException(Sentinel));
        var other = new ScriptedWorkflow(
            "order-fulfilment",
            1,
            [new ScriptedStep("reserve") { Compensation = new SentinelCompensation(Sentinel) }, new ScriptedStep("charge"), new ScriptedStep("ship")]);
        other.Step("charge").Then(StepResult.Waiting("awaiting_payment")).Then(StepResult.Waiting("awaiting_payment"));

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf("order:1", input: payload));
        await rig.Engine.ResumeAsync(workflow, "order:1", new WorkflowSignal("payment_received", payload));
        await rig.Engine.CompensateAsync(workflow, "order:1");
        await rig.Engine.GetStatusAsync("order:1");
        thrown.Add(await Assert.ThrowsAnyAsync<Exception>(() => rig.Engine.PauseAsync("order:1", "customer_request")));
        thrown.Add(await Assert.ThrowsAnyAsync<Exception>(() => rig.Engine.CancelAsync(workflow, "order:1", "customer_request")));
        thrown.Add(await Assert.ThrowsAnyAsync<Exception>(() => rig.Engine.ResumeAsync(workflow, "order:1", new WorkflowSignal("payment_received", payload))));
        thrown.Add(await Assert.ThrowsAnyAsync<Exception>(() => rig.Engine.ResumeAsync(workflow, "order:404", new WorkflowSignal("payment_received", payload))));
        thrown.Add(await Assert.ThrowsAnyAsync<Exception>(() => rig.Engine.ResumeAsync(workflow.Renamed("order-fulfilment", 2), "order:1", new WorkflowSignal("payment_received", payload))));

        await rig.Engine.StartAsync(other, EngineRig.StartOf("order:2", input: payload));
        await rig.Engine.PauseAsync("order:2", "customer_request");
        await rig.Engine.ResumeAsync(other, "order:2", new WorkflowSignal("payment_received", payload));
        await rig.Engine.CancelAsync(other, "order:2", "customer_request");
        await rig.Engine.CompensateAsync(other, "order:2");

        Assert.True(charged.Calls >= 2);
        Assert.All(thrown, error => Assert.DoesNotContain(Sentinel, error.Message, StringComparison.Ordinal));
        Assert.NotEmpty(rig.Telemetry.Activities);
        Assert.All(rig.Telemetry.Activities, activity =>
        {
            Assert.Contains(activity.OperationName, ActivityNames);
            Assert.DoesNotContain(Sentinel, activity.OperationName, StringComparison.Ordinal);
            Assert.All(activity.TagObjects, tag =>
            {
                Assert.Contains(tag.Key, ObservedRig.TagNames);
                Assert.DoesNotContain(Sentinel, Convert.ToString(tag.Value, CultureInfo.InvariantCulture), StringComparison.Ordinal);
            });
        });
        Assert.Subset(ObservedRig.TagNames.ToHashSet(), rig.Telemetry.AllTags.Select(tag => tag.Key).ToHashSet());
        Assert.NotEmpty(rig.Logs.Entries);
        Assert.Contains(rig.Logs.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.All(rig.Logs.Entries, entry =>
        {
            Assert.True(entry.Level <= LogLevel.Warning);
            Assert.Null(entry.Exception);
            Assert.DoesNotContain(Sentinel, entry.Message, StringComparison.Ordinal);
            Assert.All(entry.Values, value => Assert.DoesNotContain(Sentinel, Convert.ToString(value.Value, CultureInfo.InvariantCulture), StringComparison.Ordinal));
        });
    }

    /// <summary>Each engine call opens exactly one workflow activity, tagged with its operation, instance and, once known, the definition, status and code.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Each_engine_call_opens_one_workflow_activity_with_its_tags()
    {
        using var rig = new ObservedRig();
        var workflow = ScriptedWorkflow.Usual();
        workflow.Step("charge").Then(StepResult.Waiting("awaiting_payment")).Then(StepResult.Waiting("awaiting_payment"));

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        await rig.Engine.GetStatusAsync("order:42");
        await rig.Engine.PauseAsync("order:42", "customer_request");
        await rig.Engine.ResumeAsync(workflow, "order:42", new WorkflowSignal("payment_received"));
        await rig.Engine.CancelAsync(workflow, "order:42", "customer_request");
        await rig.Engine.CompensateAsync(workflow, "order:42");
        await rig.Engine.GetStatusAsync("order:404");

        var calls = rig.Telemetry.Named("flow.workflow");
        Assert.Equal(["start", "status", "pause", "resume", "cancel", "compensate", "status"], calls.Select(call => ObservedRig.Tag(call, "flow.operation")));
        Assert.All(calls, call => Assert.True(call.IsStopped));
        Assert.All(calls.Take(6), call => Assert.Equal("order:42", ObservedRig.Tag(call, "flow.instance_id")));
        Assert.All(calls, call => Assert.Equal("success", ObservedRig.Tag(call, "flow.outcome")));
        Assert.All(calls.Take(6), call => Assert.Equal("order-fulfilment", ObservedRig.Tag(call, "flow.workflow_name")));
        Assert.Equal("order-fulfilment", calls[0].GetTagItem("flow.workflow_name"));
        Assert.Equal(1, calls[0].GetTagItem("flow.workflow_version"));
        Assert.Equal("waiting", calls[0].GetTagItem("flow.status"));
        Assert.Equal("awaiting_payment", calls[0].GetTagItem("flow.code"));
        Assert.Equal("paused", calls[2].GetTagItem("flow.status"));
        Assert.Equal("customer_request", calls[2].GetTagItem("flow.code"));
        Assert.Equal("waiting", calls[3].GetTagItem("flow.status"));
        Assert.Equal("cancelled", calls[4].GetTagItem("flow.status"));
        Assert.Equal("cancelled", calls[5].GetTagItem("flow.status"));
        Assert.Equal("order:404", calls[6].GetTagItem("flow.instance_id"));
        Assert.Null(calls[6].GetTagItem("flow.status"));
        Assert.Equal("success", calls[6].GetTagItem("flow.outcome"));
    }

    /// <summary>Each execution of a step and each compensation opens its own activity with its tags; a retried step opens one per execution.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Each_step_and_each_compensation_opens_its_activity()
    {
        using var rig = new ObservedRig();
        var compensating = new CompensatingWorkflow("reserve", "charge");
        var workflow = new ScriptedWorkflow(
            "order-fulfilment",
            1,
            compensating.Workflow.Steps.Select(step => step.Name == "charge" ? new ScriptedStep("charge") { Retry = new StepRetry(2, TimeSpan.Zero), Compensation = step.Compensation } : step));
        workflow.Step("charge").Then(StepResult.Failed("card_declined")).Then(StepResult.Completed());
        workflow.Step("ship").Then(StepResult.Waiting("awaiting_shipment"));

        await rig.Engine.StartAsync(workflow, EngineRig.StartOf());
        await rig.Engine.CancelAsync(workflow, "order:42", "customer_request");

        var steps = rig.Telemetry.Named("flow.step");
        Assert.Equal(["reserve", "charge", "charge", "ship"], steps.Select(step => ObservedRig.Tag(step, "flow.step_name")));
        Assert.Equal(["1", "1", "2", "1"], steps.Select(step => ObservedRig.Tag(step, "flow.attempt")));
        Assert.Equal(["success", "error", "success", "success"], steps.Select(step => ObservedRig.Tag(step, "flow.outcome")));
        Assert.Equal([null, "card_declined", null, "awaiting_shipment"], steps.Select(step => ObservedRig.Tag(step, "flow.code")));
        Assert.All(steps, step =>
        {
            Assert.True(step.IsStopped);
            Assert.Equal("order:42", step.GetTagItem("flow.instance_id"));
            Assert.Equal("order-fulfilment", step.GetTagItem("flow.workflow_name"));
            Assert.Equal(1, step.GetTagItem("flow.workflow_version"));
        });

        var compensations = rig.Telemetry.Named("flow.compensation");
        Assert.Equal(["charge", "reserve"], compensations.Select(compensation => ObservedRig.Tag(compensation, "flow.step_name")));
        Assert.All(compensations, compensation =>
        {
            Assert.True(compensation.IsStopped);
            Assert.Equal("success", compensation.GetTagItem("flow.outcome"));
            Assert.Equal("order:42", compensation.GetTagItem("flow.instance_id"));
            Assert.Equal("order-fulfilment", compensation.GetTagItem("flow.workflow_name"));
            Assert.Equal(1, compensation.GetTagItem("flow.workflow_version"));
        });
    }

    /// <summary>The state wrapper opens one activity per call, tagged with the operation, the instance and the provider's type name, changes no result and passes the token on.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_state_wrapper_tags_the_operation_and_the_provider()
    {
        var telemetry = new RecordingTelemetryActivityFactory();
        var inner = new TokenSpyState(new InMemoryWorkflowState());
        var wrapper = new ObservedWorkflowState(inner, nameof(InMemoryWorkflowState), telemetry);
        var workflow = ScriptedWorkflow.Usual();
        var created = new WorkflowInstance("order:42", workflow.Name, workflow.Version, WorkflowStatus.Running, 0, "reserve", 0, false, null, null, [], "corr-1", null, EngineRig.Start, EngineRig.Start, 1);
        using var source = new CancellationTokenSource();

        Assert.Null(await wrapper.FindAsync("order:42", source.Token));
        Assert.True(await wrapper.TryCreateAsync(created, source.Token));
        Assert.False(await wrapper.TryCreateAsync(created, source.Token));
        Assert.Equal(created, await wrapper.FindAsync("order:42", source.Token));
        Assert.False(await wrapper.TrySaveAsync(created with { Revision = 5 }, 4, source.Token));
        Assert.True(await wrapper.TrySaveAsync(created with { Revision = 2 }, 1, source.Token));
        Assert.True(await wrapper.DeleteAsync("order:42", source.Token));
        Assert.False(await wrapper.DeleteAsync("order:42", source.Token));

        var calls = telemetry.Named("flow.state");
        Assert.Equal(["find", "create", "create", "find", "save", "save", "delete", "delete"], calls.Select(call => ObservedRig.Tag(call, "flow.operation")));
        Assert.All(calls, call =>
        {
            Assert.True(call.IsStopped);
            Assert.Equal("order:42", call.GetTagItem("flow.instance_id"));
            Assert.Equal("InMemoryWorkflowState", call.GetTagItem("flow.provider"));
            Assert.Equal("success", call.GetTagItem("flow.outcome"));
            Assert.Equal(4, call.TagObjects.Count());
        });
        Assert.All(inner.Tokens, token => Assert.Equal(source.Token, token));
        Assert.Equal(8, inner.Tokens.Count);
    }

    /// <summary>A refusal, a lost compare-and-set, a throwing step or compensation or state, and the caller's cancellation are tagged error or cancelled at the level they happen.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task An_error_and_a_cancellation_are_tagged_as_such()
    {
        using var refusing = new ObservedRig();
        await Assert.ThrowsAsync<WorkflowRefusedException>(() => refusing.Engine.ResumeAsync(ScriptedWorkflow.Usual(), "order:404", new WorkflowSignal("payment_received")));
        Assert.Equal("error", Assert.Single(refusing.Telemetry.Named("flow.workflow")).GetTagItem("flow.outcome"));

        var losing = new LosingState(new InMemoryWorkflowState());
        using var conflicting = new ObservedRig(losing);
        await Assert.ThrowsAsync<WorkflowConflictException>(() => conflicting.Engine.StartAsync(ScriptedWorkflow.Usual(), EngineRig.StartOf()));
        Assert.Equal("error", Assert.Single(conflicting.Telemetry.Named("flow.workflow")).GetTagItem("flow.outcome"));
        Assert.Equal("success", conflicting.Telemetry.Named("flow.state").Last(call => ObservedRig.Tag(call, "flow.operation") == "save").GetTagItem("flow.outcome"));

        using var throwing = new ObservedRig();
        var failing = new CompensatingWorkflow("reserve");
        failing.Workflow.Step("charge").Then((_, _) => throw new InvalidOperationException("the card number 4111 was refused"));
        failing.Compensation("reserve").Throws = true;
        await throwing.Engine.StartAsync(failing.Workflow, EngineRig.StartOf());
        var step = throwing.Telemetry.Named("flow.step")[^1];
        Assert.Equal("error", step.GetTagItem("flow.outcome"));
        Assert.Equal(FlowCodes.StepThrew, step.GetTagItem("flow.code"));
        Assert.Equal("error", Assert.Single(throwing.Telemetry.Named("flow.compensation")).GetTagItem("flow.outcome"));
        Assert.Equal("success", Assert.Single(throwing.Telemetry.Named("flow.workflow")).GetTagItem("flow.outcome"));
        Assert.Equal("failing", Assert.Single(throwing.Telemetry.Named("flow.workflow")).GetTagItem("flow.status"));

        using var cancelling = new ObservedRig();
        using var source = new CancellationTokenSource();
        var waiting = ScriptedWorkflow.Usual();
        waiting.Step("charge").Then(async (_, token) =>
        {
            await source.CancelAsync();
            token.ThrowIfCancellationRequested();
            return StepResult.Completed();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelling.Engine.StartAsync(waiting, EngineRig.StartOf(), source.Token));
        Assert.Equal("cancelled", Assert.Single(cancelling.Telemetry.Named("flow.workflow")).GetTagItem("flow.outcome"));
        Assert.Equal("cancelled", cancelling.Telemetry.Named("flow.step")[^1].GetTagItem("flow.outcome"));
        Assert.All(cancelling.Telemetry.Activities, activity => Assert.True(activity.IsStopped));

        using var broken = new ObservedRig(new ThrowingState());
        await Assert.ThrowsAsync<InvalidOperationException>(() => broken.Engine.GetStatusAsync("order:42"));
        Assert.Equal("error", Assert.Single(broken.Telemetry.Named("flow.state")).GetTagItem("flow.outcome"));
        Assert.Equal("error", Assert.Single(broken.Telemetry.Named("flow.workflow")).GetTagItem("flow.outcome"));

        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();
        using var cancelledState = new ObservedRig(new ThrowingState());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledState.Engine.GetStatusAsync("order:42", stopped.Token));
        Assert.Equal("cancelled", Assert.Single(cancelledState.Telemetry.Named("flow.state")).GetTagItem("flow.outcome"));
        Assert.Equal("cancelled", Assert.Single(cancelledState.Telemetry.Named("flow.workflow")).GetTagItem("flow.outcome"));
    }

    private sealed class TokenSpyState(IWorkflowState inner) : IWorkflowState
    {
        public List<CancellationToken> Tokens { get; } = [];

        public Task<WorkflowInstance?> FindAsync(string instanceId, CancellationToken cancellationToken = default)
        {
            this.Tokens.Add(cancellationToken);
            return inner.FindAsync(instanceId, cancellationToken);
        }

        public Task<bool> TryCreateAsync(WorkflowInstance instance, CancellationToken cancellationToken = default)
        {
            this.Tokens.Add(cancellationToken);
            return inner.TryCreateAsync(instance, cancellationToken);
        }

        public Task<bool> TrySaveAsync(WorkflowInstance instance, long expectedRevision, CancellationToken cancellationToken = default)
        {
            this.Tokens.Add(cancellationToken);
            return inner.TrySaveAsync(instance, expectedRevision, cancellationToken);
        }

        public Task<bool> DeleteAsync(string instanceId, CancellationToken cancellationToken = default)
        {
            this.Tokens.Add(cancellationToken);
            return inner.DeleteAsync(instanceId, cancellationToken);
        }
    }

    private sealed class LosingState(IWorkflowState inner) : IWorkflowState
    {
        public Task<WorkflowInstance?> FindAsync(string instanceId, CancellationToken cancellationToken = default) => inner.FindAsync(instanceId, cancellationToken);

        public Task<bool> TryCreateAsync(WorkflowInstance instance, CancellationToken cancellationToken = default) => inner.TryCreateAsync(instance, cancellationToken);

        public Task<bool> TrySaveAsync(WorkflowInstance instance, long expectedRevision, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<bool> DeleteAsync(string instanceId, CancellationToken cancellationToken = default) => inner.DeleteAsync(instanceId, cancellationToken);
    }

    private sealed class ThrowingState : IWorkflowState
    {
        public Task<WorkflowInstance?> FindAsync(string instanceId, CancellationToken cancellationToken = default) =>
            cancellationToken.IsCancellationRequested ? throw new OperationCanceledException(cancellationToken) : throw new InvalidOperationException("the store is down");

        public Task<bool> TryCreateAsync(WorkflowInstance instance, CancellationToken cancellationToken = default) => throw new InvalidOperationException("the store is down");

        public Task<bool> TrySaveAsync(WorkflowInstance instance, long expectedRevision, CancellationToken cancellationToken = default) => throw new InvalidOperationException("the store is down");

        public Task<bool> DeleteAsync(string instanceId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("the store is down");
    }
}
