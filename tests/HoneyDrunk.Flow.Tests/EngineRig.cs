using HoneyDrunk.Flow.Abstractions;
using HoneyDrunk.Flow.Providers.InMemory;
using HoneyDrunk.Kernel.Abstractions.Context;
using HoneyDrunk.Kernel.Abstractions.Telemetry;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>An engine over an in-memory state and a fake clock, with a telemetry factory that starts nothing.</summary>
internal sealed class EngineRig
{
    /// <summary>The instant the fake clock starts at.</summary>
    public static readonly DateTimeOffset Start = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Initializes a new instance of the <see cref="EngineRig"/> class.</summary>
    public EngineRig()
    {
        this.Engine = this.NewEngine();
    }

    /// <summary>Gets the fake clock.</summary>
    public FakeTimeProvider Time { get; } = new(Start);

    /// <summary>Gets the state every engine of the rig shares.</summary>
    public InMemoryWorkflowState State { get; } = new();

    /// <summary>Gets the engine.</summary>
    public WorkflowEngine Engine { get; }

    /// <summary>Makes a start with a correlation id and, optionally, a causation id and an input.</summary>
    /// <param name="instanceId">The instance id.</param>
    /// <param name="causationId">The causation id.</param>
    /// <param name="input">The input.</param>
    /// <returns>The start.</returns>
    public static WorkflowStart StartOf(string instanceId = "order:42", string? causationId = "cause-1", JsonElement? input = null) =>
        new(instanceId, input, "corr-1", causationId);

    /// <summary>Parses a JSON value.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The value.</returns>
    public static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>Makes another engine over the same state and clock, as a second caller would hold.</summary>
    /// <returns>The engine.</returns>
    public WorkflowEngine NewEngine() => this.NewEngine(this.Time);

    /// <summary>Makes another engine over the same state, with its own clock.</summary>
    /// <param name="time">The clock the engine reads.</param>
    /// <returns>The engine.</returns>
    public WorkflowEngine NewEngine(TimeProvider time) => new(this.State, time, new NoActivityFactory(), NullLogger<WorkflowEngine>.Instance);

    /// <summary>Reads a stored instance that must exist.</summary>
    /// <param name="instanceId">The instance id.</param>
    /// <returns>The instance.</returns>
    public async Task<WorkflowInstance> StoredAsync(string instanceId = "order:42") =>
        await this.State.FindAsync(instanceId) ?? throw new InvalidOperationException("The instance is not stored.");

    /// <summary>
    /// Stores an instance in a given status, as an earlier engine call or another process would have left it.
    /// The first <paramref name="completedSteps"/> steps of <paramref name="workflow"/> are recorded as completed.
    /// </summary>
    /// <param name="workflow">The definition the instance was started under.</param>
    /// <param name="status">The status.</param>
    /// <param name="completedSteps">How many steps are completed; the next one is the current step.</param>
    /// <param name="inFlight">Whether the current step is marked in flight.</param>
    /// <param name="instanceId">The instance id.</param>
    /// <returns>The stored instance.</returns>
    public async Task<WorkflowInstance> SeedAsync(IWorkflow workflow, WorkflowStatus status, int completedSteps, bool inFlight = false, string instanceId = "order:42")
    {
        var records = workflow.Steps.Take(completedSteps)
            .Select((step, index) => new StepRecord(step.Name, (index + 1).ToString("x32", System.Globalization.CultureInfo.InvariantCulture), null, Start, null))
            .ToArray();
        var code = status is WorkflowStatus.Running or WorkflowStatus.Completed ? null : "held_for_test";
        var instance = new WorkflowInstance(
            instanceId,
            workflow.Name,
            workflow.Version,
            status,
            completedSteps,
            status == WorkflowStatus.Completed ? null : workflow.Steps[completedSteps].Name,
            1,
            inFlight,
            code,
            null,
            records,
            "corr-1",
            "cause-1",
            Start,
            Start,
            1);
        Assert.True(await this.State.TryCreateAsync(instance));
        return instance;
    }

    private sealed class NoActivityFactory : ITelemetryActivityFactory
    {
        public Activity? Start(string name, IReadOnlyDictionary<string, object?>? additionalTags = null) => null;

        public Activity? StartExplicit(string name, IGridContext gridContext, IOperationContext? operationContext = null, IReadOnlyDictionary<string, object?>? additionalTags = null) => null;
    }
}
