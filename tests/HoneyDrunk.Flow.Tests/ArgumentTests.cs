using HoneyDrunk.Flow.Abstractions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace HoneyDrunk.Flow.Tests;

/// <summary>The engine checks the strings a host passes before it uses them, and never echoes one.</summary>
public sealed class ArgumentTests
{
    /// <summary>An instance id outside the limit is refused by name, before any state call, log line or message can carry it.</summary>
    /// <param name="kind">Which malformed id to build.</param>
    /// <param name="operation">The engine operation under test.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("empty", "resume")]
    [InlineData("too_long", "resume")]
    [InlineData("control_character", "resume")]
    [InlineData("space", "resume")]
    [InlineData("empty", "status")]
    [InlineData("too_long", "status")]
    [InlineData("control_character", "status")]
    [InlineData("space", "status")]
    public async Task A_malformed_instance_id_is_refused_without_echoing_it(string kind, string operation)
    {
        var id = kind switch
        {
            "empty" => string.Empty,
            "too_long" => new string('a', 129),
            "control_character" => "order\u0007:42",
            "space" => "order 42",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var rig = new EngineRig();
        var spy = new SpyState();
        var logger = new CapturingLogger();
        var engine = new WorkflowEngine(spy, rig.Time, new NullFactory(), logger);

        var refused = await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            if (operation == "resume")
            {
                await engine.ResumeAsync(ScriptedWorkflow.Usual(), id, new WorkflowSignal("payment_received"));
            }
            else
            {
                await engine.GetStatusAsync(id);
            }
        });

        Assert.Equal("instanceId", refused.ParamName);
        if (id.Length > 0)
        {
            Assert.DoesNotContain(id, refused.Message, StringComparison.Ordinal);
        }

        Assert.Equal(0, spy.Calls);
        Assert.Empty(logger.Messages);
    }

    /// <summary>An instance id outside the limit is refused by name on pause, cancel and compensate too, before any state call, log line or message can carry it.</summary>
    /// <param name="kind">Which malformed id to build.</param>
    /// <param name="operation">The engine operation under test.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("empty", "pause")]
    [InlineData("too_long", "pause")]
    [InlineData("control_character", "pause")]
    [InlineData("space", "pause")]
    [InlineData("empty", "cancel")]
    [InlineData("too_long", "cancel")]
    [InlineData("control_character", "cancel")]
    [InlineData("space", "cancel")]
    [InlineData("empty", "compensate")]
    [InlineData("too_long", "compensate")]
    [InlineData("control_character", "compensate")]
    [InlineData("space", "compensate")]
    public async Task A_malformed_instance_id_is_refused_by_pause_cancel_and_compensate(string kind, string operation)
    {
        var id = MalformedId(kind);
        var (engine, spy, logger) = this.Rig();

        var refused = await Assert.ThrowsAsync<ArgumentException>(() => Run(engine, operation, id, "customer_request"));

        Assert.Equal("instanceId", refused.ParamName);
        if (id.Length > 0)
        {
            Assert.DoesNotContain(id, refused.Message, StringComparison.Ordinal);
        }

        Assert.Equal(0, spy.Calls);
        Assert.Empty(logger.Messages);
    }

    /// <summary>A reason code outside the limit is refused by name on pause and cancel, without echoing it.</summary>
    /// <param name="kind">Which malformed code to build.</param>
    /// <param name="operation">The engine operation under test.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("empty", "pause")]
    [InlineData("too_long", "pause")]
    [InlineData("upper_case", "pause")]
    [InlineData("space", "pause")]
    [InlineData("empty", "cancel")]
    [InlineData("too_long", "cancel")]
    [InlineData("upper_case", "cancel")]
    [InlineData("space", "cancel")]
    public async Task A_malformed_reason_code_is_refused_without_echoing_it(string kind, string operation)
    {
        var code = kind switch
        {
            "empty" => string.Empty,
            "too_long" => new string('a', 65),
            "upper_case" => "Customer_Request",
            "space" => "customer request",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var (engine, spy, logger) = this.Rig();

        var refused = await Assert.ThrowsAsync<ArgumentException>(() => Run(engine, operation, "order:42", code));

        Assert.Equal("reasonCode", refused.ParamName);
        if (code.Length > 0)
        {
            Assert.DoesNotContain(code, refused.Message, StringComparison.Ordinal);
        }

        Assert.Equal(0, spy.Calls);
        Assert.Empty(logger.Messages);
    }

    private static string MalformedId(string kind) => kind switch
    {
        "empty" => string.Empty,
        "too_long" => new string('a', 129),
        "control_character" => "order:42",
        "space" => "order 42",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static Task Run(WorkflowEngine engine, string operation, string instanceId, string reasonCode) => operation switch
    {
        "pause" => engine.PauseAsync(instanceId, reasonCode),
        "cancel" => engine.CancelAsync(ScriptedWorkflow.Usual(), instanceId, reasonCode),
        "compensate" => engine.CompensateAsync(ScriptedWorkflow.Usual(), instanceId),
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    private (WorkflowEngine engine, SpyState spy, CapturingLogger logger) Rig()
    {
        var rig = new EngineRig();
        var spy = new SpyState();
        var logger = new CapturingLogger();
        return (new WorkflowEngine(spy, rig.Time, new NullFactory(), logger), spy, logger);
    }

    private sealed class SpyState : IWorkflowState
    {
        public int Calls { get; private set; }

        public Task<WorkflowInstance?> FindAsync(string instanceId, CancellationToken cancellationToken = default)
        {
            this.Calls++;
            return Task.FromResult<WorkflowInstance?>(null);
        }

        public Task<bool> TryCreateAsync(WorkflowInstance instance, CancellationToken cancellationToken = default)
        {
            this.Calls++;
            return Task.FromResult(false);
        }

        public Task<bool> TrySaveAsync(WorkflowInstance instance, long expectedRevision, CancellationToken cancellationToken = default)
        {
            this.Calls++;
            return Task.FromResult(false);
        }

        public Task<bool> DeleteAsync(string instanceId, CancellationToken cancellationToken = default)
        {
            this.Calls++;
            return Task.FromResult(false);
        }
    }

    private sealed class CapturingLogger : ILogger<WorkflowEngine>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            this.Messages.Add(formatter(state, exception));
    }

    private sealed class NullFactory : HoneyDrunk.Kernel.Abstractions.Telemetry.ITelemetryActivityFactory
    {
        public System.Diagnostics.Activity? Start(string name, IReadOnlyDictionary<string, object?>? additionalTags = null) => null;

        public System.Diagnostics.Activity? StartExplicit(string name, HoneyDrunk.Kernel.Abstractions.Context.IGridContext gridContext, HoneyDrunk.Kernel.Abstractions.Context.IOperationContext? operationContext = null, IReadOnlyDictionary<string, object?>? additionalTags = null) => null;
    }
}
