using System.Globalization;
using System.Text.Json;
using Xunit;

namespace HoneyDrunk.Flow.Abstractions.Tests;

/// <summary>The checks each record makes in its constructor, and what its text shows.</summary>
public sealed class RecordTests
{
    private const string Sentinel = "FLOW-PAYLOAD-SENTINEL-9913";
    private const string Execution = "0192f3a47b2c7d1e8f3a4b5c6d7e8f90";

    private static readonly DateTimeOffset At = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Instance ids matching the pinned pattern are accepted by every record that carries one; any other
    /// is refused, naming the parameter.
    /// </summary>
    /// <param name="token">The id, or a length or character token.</param>
    /// <param name="accepted">Whether the id is accepted.</param>
    [Theory]
    [InlineData("a", true)]
    [InlineData("order:42", true)]
    [InlineData("0.order_fulfilment-2", true)]
    [InlineData("len:128", true)]
    [InlineData("", false)]
    [InlineData("A", false)]
    [InlineData("-x", false)]
    [InlineData(".x", false)]
    [InlineData("len:129", false)]
    [InlineData("a b", false)]
    [InlineData("char:e9", false)]
    [InlineData("a/b", false)]
    [InlineData("a\n", false)]
    public void Instance_ids_follow_the_pattern(string token, bool accepted)
    {
        var id = Expand(token);
        if (accepted)
        {
            Assert.Equal(id, Start(id).InstanceId);
            Assert.Equal(id, Snapshot(id).InstanceId);
            Assert.Equal(id, Context(id).InstanceId);
            Assert.Equal(id, Instance(id).InstanceId);
            return;
        }

        Assert.Equal("InstanceId", Assert.ThrowsAny<ArgumentException>(() => Start(id)).ParamName);
        Assert.Equal("InstanceId", Assert.ThrowsAny<ArgumentException>(() => Snapshot(id)).ParamName);
        Assert.Equal("InstanceId", Assert.ThrowsAny<ArgumentException>(() => Context(id)).ParamName);
        Assert.Equal("InstanceId", Assert.ThrowsAny<ArgumentException>(() => Instance(id)).ParamName);
    }

    /// <summary>Workflow, step and signal names share the id alphabet with a limit of 64 characters.</summary>
    /// <param name="token">The name, or a length token.</param>
    /// <param name="accepted">Whether the name is accepted.</param>
    [Theory]
    [InlineData("reserve", true)]
    [InlineData("order-fulfilment", true)]
    [InlineData("len:64", true)]
    [InlineData("", false)]
    [InlineData("Reserve", false)]
    [InlineData("len:65", false)]
    [InlineData("_reserve", false)]
    public void Names_follow_the_pattern(string token, bool accepted)
    {
        var name = Expand(token);
        if (accepted)
        {
            Assert.Equal(name, new WorkflowSignal(name).Name);
            Assert.Equal(name, new StepRecord(name, Execution, null, At, null).Name);
            var snapshot = new WorkflowSnapshot("order:42", name, 1, WorkflowStatus.Running, name, null, At);
            Assert.Equal(name, snapshot.WorkflowName);
            Assert.Equal(name, snapshot.CurrentStep);
            return;
        }

        Assert.Equal("Name", Assert.ThrowsAny<ArgumentException>(() => new WorkflowSignal(name)).ParamName);
        Assert.Equal("Name", Assert.ThrowsAny<ArgumentException>(() => new StepRecord(name, Execution, null, At, null)).ParamName);
        Assert.Equal("WorkflowName", Assert.ThrowsAny<ArgumentException>(() => new WorkflowSnapshot("order:42", name, 1, WorkflowStatus.Running, null, null, At)).ParamName);
        Assert.Equal("StepName", Assert.ThrowsAny<ArgumentException>(() => new CompensationContext("order:42", "order-fulfilment", name, null, "payment_declined", "corr-1", null)).ParamName);
    }

    /// <summary>Codes are 1 to 64 characters of a-z, 0-9 and the underscore.</summary>
    /// <param name="token">The code, or a length token.</param>
    /// <param name="accepted">Whether the code is accepted.</param>
    [Theory]
    [InlineData("payment_declined", true)]
    [InlineData("a1_", true)]
    [InlineData("len:64", true)]
    [InlineData("", false)]
    [InlineData("Declined", false)]
    [InlineData("payment-declined", false)]
    [InlineData("payment declined", false)]
    [InlineData("len:65", false)]
    public void Codes_are_lower_case_letters_digits_and_underscores(string token, bool accepted)
    {
        var code = Expand(token);
        if (accepted)
        {
            Assert.Equal(code, StepResult.Waiting(code).Code);
            Assert.Equal(code, StepResult.Failed(code).Code);
            Assert.Equal(code, new WorkflowSnapshot("order:42", "order-fulfilment", 1, WorkflowStatus.Waiting, "reserve", code, At).Code);
            Assert.Equal(code, new CompensationContext("order:42", "order-fulfilment", "reserve", null, code, "corr-1", null).Code);
            Assert.Equal(code, new WorkflowRefusedException(code, "refused").Code);
            return;
        }

        Assert.Equal("Code", Assert.ThrowsAny<ArgumentException>(() => StepResult.Waiting(code)).ParamName);
        Assert.Equal("Code", Assert.ThrowsAny<ArgumentException>(() => StepResult.Failed(code)).ParamName);
        Assert.Equal("Code", Assert.ThrowsAny<ArgumentException>(() => new WorkflowSnapshot("order:42", "order-fulfilment", 1, WorkflowStatus.Waiting, "reserve", code, At)).ParamName);
        Assert.Equal("Code", Assert.ThrowsAny<ArgumentException>(() => new CompensationContext("order:42", "order-fulfilment", "reserve", null, code, "corr-1", null)).ParamName);
    }

    /// <summary>An input, an output and a signal payload hold at most 4,000 characters when serialized.</summary>
    [Fact]
    public void Payloads_hold_at_most_4000_characters()
    {
        Assert.NotNull(Start("order:42", Json(4_000)).Input);
        Assert.Equal("Input", Assert.ThrowsAny<ArgumentException>(() => Start("order:42", Json(4_001))).ParamName);

        Assert.NotNull(StepResult.Completed(Json(4_000)).Output);
        Assert.Equal("Output", Assert.ThrowsAny<ArgumentException>(() => StepResult.Completed(Json(4_001))).ParamName);
        Assert.NotNull(new StepRecord("reserve", Execution, Json(4_000), At, null).Output);
        Assert.Equal("Output", Assert.ThrowsAny<ArgumentException>(() => new StepRecord("reserve", Execution, Json(4_001), At, null)).ParamName);

        Assert.NotNull(new WorkflowSignal("approved", Json(4_000)).Payload);
        Assert.Equal("Payload", Assert.ThrowsAny<ArgumentException>(() => new WorkflowSignal("approved", Json(4_001))).ParamName);

        Assert.Equal("Input", Assert.ThrowsAny<ArgumentException>(() => Instance("order:42", Json(4_001))).ParamName);
        Assert.Equal("Output", Assert.ThrowsAny<ArgumentException>(() => new CompensationContext("order:42", "order-fulfilment", "reserve", Json(4_001), "payment_declined", "corr-1", null)).ParamName);
    }

    /// <summary>An input, an output and a signal payload nest at most 32 levels deep, however the element was parsed.</summary>
    [Fact]
    public void Payloads_nest_at_most_32_levels()
    {
        var ok = Nested(32);
        var tooDeep = Nested(33);
        var huge = DeepButShort(1_900);

        // The payload fits the length limit, so only the depth rule can refuse it.
        Assert.True(huge.GetRawText().Length <= 4_000);

        Assert.NotNull(Start("order:42", ok).Input);
        Assert.NotNull(StepResult.Completed(ok).Output);
        Assert.NotNull(new WorkflowSignal("approved", ok).Payload);
        Assert.NotNull(new StepRecord("reserve", Execution, ok, At, null).Output);

        Assert.Equal("Input", Assert.ThrowsAny<ArgumentException>(() => Start("order:42", tooDeep)).ParamName);
        Assert.Equal("Output", Assert.ThrowsAny<ArgumentException>(() => StepResult.Completed(tooDeep)).ParamName);
        Assert.Equal("Payload", Assert.ThrowsAny<ArgumentException>(() => new WorkflowSignal("approved", tooDeep)).ParamName);
        var refusal = Assert.ThrowsAny<ArgumentException>(() => Start("order:42", huge));
        Assert.Equal("Input", refusal.ParamName);
        Assert.Contains("nest at most 32 levels", refusal.Message, StringComparison.Ordinal);
        Assert.Equal("Output", Assert.ThrowsAny<ArgumentException>(() => StepResult.Completed(huge)).ParamName);
        Assert.Equal("Payload", Assert.ThrowsAny<ArgumentException>(() => new WorkflowSignal("approved", huge)).ParamName);
    }

    /// <summary>An input, an output and a signal payload are JSON objects: anything else is refused.</summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="accepted">Whether it is accepted.</param>
    [Theory]
    [InlineData("{}", true)]
    [InlineData("{\"a\":1}", true)]
    [InlineData("1", false)]
    [InlineData("\"x\"", false)]
    [InlineData("true", false)]
    [InlineData("[1]", false)]
    [InlineData("null", false)]
    public void Payloads_are_JSON_objects(string json, bool accepted)
    {
        using var document = JsonDocument.Parse(json);
        var value = document.RootElement;
        var attempts = new (string param, Func<object> make)[]
        {
            ("Input", () => Start("order:42", value)),
            ("Output", () => StepResult.Completed(value)),
            ("Payload", () => new WorkflowSignal("approved", value)),
        };

        foreach (var (param, make) in attempts)
        {
            if (accepted)
            {
                Assert.NotNull(make());
            }
            else
            {
                var refused = Assert.ThrowsAny<ArgumentException>(make);
                Assert.Equal(param, refused.ParamName);
                Assert.DoesNotContain(json, refused.Message, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>A payload is a copy: disposing the document it came from does not change it.</summary>
    [Fact]
    public void Payloads_are_copied_on_the_way_in()
    {
        JsonElement element;
        using (var document = JsonDocument.Parse("{\"sku\":\"a-1\"}"))
        {
            element = document.RootElement;
            var signal = new WorkflowSignal("approved", element);
            document.Dispose();
            Assert.Equal("{\"sku\":\"a-1\"}", signal.Payload!.Value.GetRawText());
        }

        Assert.Equal("a-1", new WorkflowSignal("approved", JsonSerializer.SerializeToElement(new { sku = "a-1" })).Payload!.Value.GetProperty("sku").GetString());
    }

    /// <summary>Correlation and causation ids are 1 to 128 characters with no control character.</summary>
    [Fact]
    public void Correlation_and_causation_ids_are_bounded()
    {
        Assert.Equal("c", new WorkflowStart("order:42", null, "c").CorrelationId);
        var longest = new WorkflowStart("order:42", null, new string('c', 128), new string('d', 128));
        Assert.Equal(new string('c', 128), longest.CorrelationId);
        Assert.Equal(new string('d', 128), longest.CausationId);
        Assert.Null(new WorkflowStart("order:42", null, "c").CausationId);

        Assert.Equal("CorrelationId", Assert.ThrowsAny<ArgumentException>(() => new WorkflowStart("order:42", null, string.Empty)).ParamName);
        Assert.Equal("CorrelationId", Assert.ThrowsAny<ArgumentException>(() => new WorkflowStart("order:42", null, new string('c', 129))).ParamName);
        Assert.Equal("CorrelationId", Assert.ThrowsAny<ArgumentException>(() => new WorkflowStart("order:42", null, "a\nb")).ParamName);
        Assert.Equal("CausationId", Assert.ThrowsAny<ArgumentException>(() => new WorkflowStart("order:42", null, "c", string.Empty)).ParamName);
        Assert.Equal("CausationId", Assert.ThrowsAny<ArgumentException>(() => new WorkflowStart("order:42", null, "c", "a\tb")).ParamName);
    }

    /// <summary>A step runs 1 to 10 times and waits 0 to 5 minutes between runs.</summary>
    [Fact]
    public void Retry_bounds_hold()
    {
        Assert.Equal(1, new StepRetry(1, TimeSpan.Zero).MaxAttempts);
        Assert.Equal(10, new StepRetry(10, TimeSpan.FromMinutes(5)).MaxAttempts);
        Assert.Equal(TimeSpan.FromMinutes(5), new StepRetry(3, TimeSpan.FromMinutes(5)).Delay);

        Assert.Equal("MaxAttempts", Assert.ThrowsAny<ArgumentException>(() => new StepRetry(0, TimeSpan.Zero)).ParamName);
        Assert.Equal("MaxAttempts", Assert.ThrowsAny<ArgumentException>(() => new StepRetry(11, TimeSpan.Zero)).ParamName);
        Assert.Equal("Delay", Assert.ThrowsAny<ArgumentException>(() => new StepRetry(3, TimeSpan.FromMinutes(5) + TimeSpan.FromTicks(1))).ParamName);
        Assert.Equal("Delay", Assert.ThrowsAny<ArgumentException>(() => new StepRetry(3, TimeSpan.FromTicks(-1))).ParamName);

        Assert.Equal(1, StepRetry.None.MaxAttempts);
        Assert.Equal(TimeSpan.Zero, StepRetry.None.Delay);
    }

    /// <summary>A completed result has no code; a waiting or failed result needs one and carries no output.</summary>
    [Fact]
    public void Step_results_keep_their_shape()
    {
        var completed = StepResult.Completed();
        Assert.Equal(StepOutcome.Completed, completed.Outcome);
        Assert.Null(completed.Code);
        Assert.Null(completed.Output);
        Assert.Equal(10, StepResult.Completed(Json(10)).Output!.Value.GetRawText().Length);

        var waiting = StepResult.Waiting("awaiting_payment");
        Assert.Equal(StepOutcome.Waiting, waiting.Outcome);
        Assert.Equal("awaiting_payment", waiting.Code);
        Assert.Null(waiting.Output);

        var failed = StepResult.Failed("payment_declined");
        Assert.Equal(StepOutcome.Failed, failed.Outcome);
        Assert.Equal("payment_declined", failed.Code);
        Assert.Null(failed.Output);

        Assert.ThrowsAny<ArgumentException>(() => new StepResult(StepOutcome.Completed, null, "oops"));
        Assert.ThrowsAny<ArgumentException>(() => new StepResult(StepOutcome.Waiting, null, null));
        Assert.ThrowsAny<ArgumentException>(() => new StepResult(StepOutcome.Failed, null, null));
        Assert.ThrowsAny<ArgumentException>(() => new StepResult(StepOutcome.Waiting, Json(10), "awaiting_payment"));
        Assert.ThrowsAny<ArgumentException>(() => new StepResult(StepOutcome.Failed, Json(10), "payment_declined"));
        Assert.ThrowsAny<ArgumentException>(() => new StepResult((StepOutcome)9, null, null));
    }

    /// <summary>An instance holds a version of 1 or more, a step position of 0 to 32, a revision of 1 or more and at most 32 completed steps.</summary>
    [Fact]
    public void Instances_keep_their_bounds()
    {
        Assert.Equal("WorkflowVersion", Assert.ThrowsAny<ArgumentException>(() => Instance("order:42", version: 0)).ParamName);
        Assert.Equal("CurrentStep", Assert.ThrowsAny<ArgumentException>(() => Instance("order:42", currentStep: -1)).ParamName);
        Assert.Equal("CurrentStep", Assert.ThrowsAny<ArgumentException>(() => Instance("order:42", currentStep: 33)).ParamName);
        Assert.Equal(32, Instance("order:42", currentStep: 32).CurrentStep);
        Assert.Equal("Attempt", Assert.ThrowsAny<ArgumentException>(() => Instance("order:42", attempt: -1)).ParamName);
        Assert.Equal("Revision", Assert.ThrowsAny<ArgumentException>(() => Instance("order:42", revision: 0)).ParamName);
        Assert.Equal("Status", Assert.ThrowsAny<ArgumentException>(() => Instance("order:42", status: (WorkflowStatus)99)).ParamName);

        var steps = Enumerable.Range(0, 32).Select(i => new StepRecord("step-" + i.ToString(CultureInfo.InvariantCulture), Execution, null, At, null)).ToArray();
        Assert.Equal(32, Instance("order:42", steps: steps).Steps.Count);
        Assert.Equal("Steps", Assert.ThrowsAny<ArgumentException>(() => Instance("order:42", steps: [.. steps, steps[0]])).ParamName);

        var copy = steps.ToList();
        var instance = Instance("order:42", steps: copy);
        copy.Clear();
        Assert.Equal(32, instance.Steps.Count);
    }

    /// <summary>The current step's name is a valid name, and it is null exactly when the instance is completed.</summary>
    [Fact]
    public void The_current_step_name_is_null_exactly_when_completed()
    {
        Assert.Equal("reserve", Instance("order:42").CurrentStepName);
        Assert.Null(Instance("order:42", status: WorkflowStatus.Completed).CurrentStepName);
        Assert.Equal("CurrentStepName", Assert.ThrowsAny<ArgumentException>(() => new WorkflowInstance("order:42", "order-fulfilment", 1, WorkflowStatus.Running, 0, null, 0, false, null, null, [], "corr-1", null, At, At, 1)).ParamName);
        Assert.Equal("CurrentStepName", Assert.ThrowsAny<ArgumentException>(() => new WorkflowInstance("order:42", "order-fulfilment", 1, WorkflowStatus.Completed, 0, "reserve", 0, false, null, null, [], "corr-1", null, At, At, 1)).ParamName);
        Assert.Equal("CurrentStepName", Assert.ThrowsAny<ArgumentException>(() => new WorkflowInstance("order:42", "order-fulfilment", 1, WorkflowStatus.Running, 0, "Reserve", 0, false, null, null, [], "corr-1", null, At, At, 1)).ParamName);
    }

    /// <summary>A <c>with</c> expression is checked the same way as the constructor.</summary>
    [Fact]
    public void With_expressions_are_checked()
    {
        var instance = Instance("order:42");

        Assert.Equal(WorkflowStatus.Waiting, (instance with { Status = WorkflowStatus.Waiting, Code = "awaiting_payment" }).Status);
        Assert.Equal(2, (instance with { Revision = 2 }).Revision);
        Assert.Equal("Revision", Assert.ThrowsAny<ArgumentException>(() => instance with { Revision = 0 }).ParamName);
        Assert.Equal("Code", Assert.ThrowsAny<ArgumentException>(() => instance with { Code = "Bad Code" }).ParamName);
        Assert.Equal("Input", Assert.ThrowsAny<ArgumentException>(() => instance with { Input = Json(4_001) }).ParamName);
        Assert.Equal("MaxAttempts", Assert.ThrowsAny<ArgumentException>(() => StepRetry.None with { MaxAttempts = 11 }).ParamName);
    }

    /// <summary>The outputs a step sees are keyed by step name and are a read-only copy.</summary>
    [Fact]
    public void Step_context_outputs_are_a_read_only_copy_keyed_by_step_name()
    {
        var outputs = new Dictionary<string, JsonElement?>(StringComparer.Ordinal) { ["reserve"] = Json(10) };
        var context = new StepContext("order:42", "order-fulfilment", "charge", Execution, 1, false, null, outputs, null, "corr-1", null);
        outputs["ship"] = null;

        Assert.Equal(["reserve"], context.Outputs.Keys);
        Assert.False(context.Outputs is IDictionary<string, JsonElement?> { IsReadOnly: false });

        var bad = new Dictionary<string, JsonElement?>(StringComparer.Ordinal) { ["Reserve"] = null };
        Assert.Equal("Outputs", Assert.ThrowsAny<ArgumentException>(() => new StepContext("order:42", "order-fulfilment", "charge", Execution, 1, false, null, bad, null, "corr-1", null)).ParamName);
        Assert.Equal("ExecutionId", Assert.ThrowsAny<ArgumentException>(() => new StepContext("order:42", "order-fulfilment", "charge", "NOT-AN-ID", 1, false, null, outputs, null, "corr-1", null)).ParamName);
        Assert.Equal("Attempt", Assert.ThrowsAny<ArgumentException>(() => new StepContext("order:42", "order-fulfilment", "charge", Execution, 0, false, null, outputs, null, "corr-1", null)).ParamName);
    }

    /// <summary>The exceptions name the instance id or the refusal code and no payload.</summary>
    [Fact]
    public void Exceptions_refuse_what_they_cannot_name()
    {
        Assert.Contains("order:42", new WorkflowConflictException("order:42").Message, StringComparison.Ordinal);
        Assert.ThrowsAny<ArgumentException>(() => new WorkflowRefusedException("Not A Code", "message"));
    }

    /// <summary>No record prints an input, an output or a payload (ADR-0024 D10).</summary>
    [Fact]
    public void No_ToString_prints_a_payload()
    {
        var payload = JsonSerializer.SerializeToElement(new { secret = Sentinel });
        var outputs = new Dictionary<string, JsonElement?>(StringComparer.Ordinal) { ["reserve"] = payload };
        var record = new StepRecord("reserve", Execution, payload, At, null);
        var printed = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["WorkflowStart"] = new WorkflowStart("order:42", payload, "corr-1").ToString(),
            ["WorkflowSignal"] = new WorkflowSignal("approved", payload).ToString(),
            ["StepResult"] = StepResult.Completed(payload).ToString(),
            ["StepContext"] = new StepContext("order:42", "order-fulfilment", "charge", Execution, 1, false, payload, outputs, new WorkflowSignal("approved", payload), "corr-1", null).ToString(),
            ["CompensationContext"] = new CompensationContext("order:42", "order-fulfilment", "reserve", payload, "payment_declined", "corr-1", null).ToString(),
            ["StepRecord"] = record.ToString(),
            ["WorkflowInstance"] = Instance("order:42", payload, [record]).ToString(),
        };

        var leaking = printed.Where(pair => pair.Value.Contains(Sentinel, StringComparison.Ordinal)).Select(pair => pair.Key);
        Assert.Empty(leaking);
        Assert.Contains("order:42", printed["WorkflowInstance"], StringComparison.Ordinal);
        Assert.Contains("StepName = charge", printed["StepContext"], StringComparison.Ordinal);
    }

    private static WorkflowStart Start(string id, JsonElement? input = null) => new(id, input, "corr-1");

    private static WorkflowSnapshot Snapshot(string id) =>
        new(id, "order-fulfilment", 1, WorkflowStatus.Running, "reserve", null, At);

    private static StepContext Context(string id) =>
        new(id, "order-fulfilment", "reserve", Execution, 1, false, null, new Dictionary<string, JsonElement?>(), null, "corr-1", null);

    private static WorkflowInstance Instance(
        string id,
        JsonElement? input = null,
        IReadOnlyList<StepRecord>? steps = null,
        int version = 1,
        int currentStep = 0,
        int attempt = 0,
        long revision = 1,
        WorkflowStatus status = WorkflowStatus.Running) =>
        new(id, "order-fulfilment", version, status, currentStep, status == WorkflowStatus.Completed ? null : "reserve", attempt, false, null, input, steps ?? [], "corr-1", null, At, At, revision);

    // A payload of the given depth: the top-level object is level 1, so depth 1 is {"a":1}.
    private static JsonElement Nested(int depth)
    {
        var text = string.Concat(Enumerable.Repeat("{\"a\":", depth - 1)) + "{}" + new string('}', depth - 1);
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 4_000 });
        return document.RootElement.Clone();
    }

    // An object holding arrays nested to the given depth: two characters a level, so about 1,900 levels fit in 4,000 characters.
    private static JsonElement DeepButShort(int depth)
    {
        var text = "{\"a\":" + new string('[', depth - 1) + new string(']', depth - 1) + "}";
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 4_000 });
        return document.RootElement.Clone();
    }

    private static JsonElement Json(int rawLength)
    {
        using var document = JsonDocument.Parse("{\"k\":\"" + new string('x', rawLength - 8) + "\"}");
        return document.RootElement.Clone();
    }

    private static string Expand(string token) => token switch
    {
        _ when token.StartsWith("len:", StringComparison.Ordinal) => new string('a', int.Parse(token["len:".Length..], CultureInfo.InvariantCulture)),
        _ when token.StartsWith("char:", StringComparison.Ordinal) => ((char)int.Parse(token["char:".Length..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString(),
        _ => token,
    };
}
