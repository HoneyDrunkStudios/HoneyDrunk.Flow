using HoneyDrunk.Flow.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using System.Text.Json;
using Xunit;
using static HoneyDrunk.Flow.Providers.Contract.TestInstances;

namespace HoneyDrunk.Flow.Providers.Data.Tests;

/// <summary>The shape of the table, read from the model, and the two encodings that fill its text columns.</summary>
public sealed class MappingTests : IDisposable
{
    private readonly SqliteDatabase database = new();

    /// <summary>The model maps one singular table in the <c>flow</c> schema with its named key.</summary>
    [Fact]
    public void Model_maps_one_singular_table_in_the_flow_schema()
    {
        using var context = this.database.CreateContext();

        var type = Assert.Single(Design(context).GetEntityTypes());

        Assert.Equal("flow", type.GetSchema());
        Assert.Equal("WorkflowInstance", type.GetTableName());
        Assert.Equal("PK_WorkflowInstance", type.FindPrimaryKey()!.GetName());
        Assert.Equal(["Id"], type.FindPrimaryKey()!.Properties.Select(property => property.Name));
    }

    /// <summary>Every column has the pinned name, type, length, character set and nullability.</summary>
    [Fact]
    public void Columns_and_lengths_match_the_pinned_table()
    {
        using var context = this.database.CreateContext();
        var type = Assert.Single(Design(context).GetEntityTypes());

        var columns = type.GetProperties().Select(Describe);

        Assert.Equal(
            [
                "Attempt Int32 length= fixed=False unicode= null=False",
                "CausationId String length=128 fixed=False unicode=True null=True",
                "Code String length=64 fixed=False unicode=False null=True",
                "CorrelationId String length=128 fixed=False unicode=True null=False",
                "CreatedAt DateTimeOffset length= fixed=False unicode= null=False",
                "CurrentStep Int32 length= fixed=False unicode= null=False",
                "CurrentStepName String length=64 fixed=False unicode=False null=True",
                "Id String length=128 fixed=False unicode=False null=False",
                "InputJson String length=4000 fixed=False unicode=True null=True",
                "IsStepInFlight Boolean length= fixed=False unicode= null=False",
                "ModifiedAt DateTimeOffset length= fixed=False unicode= null=False",
                "Revision Int64 length= fixed=False unicode= null=False",
                "Status String length=12 fixed=False unicode=False null=False",
                "StepsJson String length= fixed=False unicode=True null=False",
                "WorkflowName String length=64 fixed=False unicode=False null=False",
                "WorkflowVersion Int32 length= fixed=False unicode= null=False",
            ],
            columns.Order(StringComparer.Ordinal));
    }

    /// <summary>The stored status is one of eight lower-case words, in both directions, and an unknown word is refused.</summary>
    [Fact]
    public void Status_codes_are_the_eight_lower_case_words()
    {
        var expected = new Dictionary<WorkflowStatus, string>
        {
            [WorkflowStatus.Running] = "running",
            [WorkflowStatus.Waiting] = "waiting",
            [WorkflowStatus.Paused] = "paused",
            [WorkflowStatus.Failing] = "failing",
            [WorkflowStatus.Cancelling] = "cancelling",
            [WorkflowStatus.Completed] = "completed",
            [WorkflowStatus.Failed] = "failed",
            [WorkflowStatus.Cancelled] = "cancelled",
        };

        Assert.Equal(Enum.GetValues<WorkflowStatus>().Order(), expected.Keys.Order());
        foreach (var (status, word) in expected)
        {
            Assert.Equal(word, WorkflowStatusCodes.ToCode(status));
            Assert.Equal(status, WorkflowStatusCodes.FromCode(word));
        }

        var refused = Assert.Throws<InvalidOperationException>(() => WorkflowStatusCodes.FromCode("Running-ish"));
        Assert.Contains("Status", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Running-ish", refused.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkflowStatusCodes.ToCode((WorkflowStatus)99));
    }

    /// <summary>A step output round-trips through the steps column: null, an empty object, and non-ASCII text with a nested array.</summary>
    [Fact]
    public void A_step_output_round_trips_through_StepsJson()
    {
        StepRecord[] steps =
        [
            Step("reserve", null),
            Step("charge", Json("{}")),
            Step("audit", Nested(32)),
            Step("ship", Json("""{"note":"Zoë – 荷物 ✓","lines":[{"sku":"A-1","tags":["x","y"]},[1,2.50,null,true]]}"""), compensated: true),
        ];

        var text = StepsJson.Write(steps);
        var back = StepsJson.Read(text);

        Assert.Equal(steps.Length, back.Count);
        for (var index = 0; index < steps.Length; index++)
        {
            Assert.Equal(steps[index].Name, back[index].Name);
            Assert.Equal(steps[index].ExecutionId, back[index].ExecutionId);
            Assert.Equal(steps[index].Output?.GetRawText(), back[index].Output?.GetRawText());
            Assert.Equal(steps[index].CompletedAt, back[index].CompletedAt);
            Assert.Equal(steps[index].CompensatedAt, back[index].CompensatedAt);
        }

        using var document = JsonDocument.Parse(text);
        var third = document.RootElement[3];
        Assert.Equal(JsonValueKind.Object, third.GetProperty("output").ValueKind);
        Assert.Equal("2026-12-01T09:01:00.0000000Z", third.GetProperty("completedAt").GetString());
        Assert.Equal("2026-12-01T09:02:00.0000000Z", third.GetProperty("compensatedAt").GetString());
        Assert.Equal(JsonValueKind.Null, document.RootElement[0].GetProperty("output").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement[0].GetProperty("compensatedAt").ValueKind);
    }

    /// <summary>A stored document that is not the expected shape throws without echoing its content.</summary>
    /// <param name="stored">The stored text.</param>
    [Theory]
    [InlineData("not json FLOW-DATA-SENTINEL-6b2e")]
    [InlineData("""{"name":"FLOW-DATA-SENTINEL-6b2e"}""")]
    [InlineData("""["FLOW-DATA-SENTINEL-6b2e"]""")]
    [InlineData("""[{"name":"reserve","executionId":"0190a1b2c3d47e5f8a9b0c1d2e3f4a5b","output":"FLOW-DATA-SENTINEL-6b2e","completedAt":"2026-12-01T09:01:00.0000000Z","compensatedAt":null}]""")]
    [InlineData("""[{"name":"reserve","executionId":"0190a1b2c3d47e5f8a9b0c1d2e3f4a5b","output":null,"completedAt":"FLOW-DATA-SENTINEL-6b2e","compensatedAt":null}]""")]
    [InlineData("""[{"name":"reserve","executionId":"0190a1b2c3d47e5f8a9b0c1d2e3f4a5b","output":null,"completedAt":"2026-12-01T09:01:00.0000000Z","compensatedAt":null,"extra":"FLOW-DATA-SENTINEL-6b2e"}]""")]
    [InlineData("""[{"name":"BAD NAME FLOW-DATA-SENTINEL-6b2e","executionId":"0190a1b2c3d47e5f8a9b0c1d2e3f4a5b","output":null,"completedAt":"2026-12-01T09:01:00.0000000Z","compensatedAt":null}]""")]
    public void A_stored_steps_document_of_the_wrong_shape_is_refused_without_its_content(string stored)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => StepsJson.Read(stored));

        Assert.Contains("StepsJson", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("FLOW-DATA-SENTINEL-6b2e", refused.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The bound is 524,288 bytes; text past it is refused on write and nothing offered is echoed.</summary>
    [Fact]
    public void Steps_text_past_the_bound_is_refused_on_write()
    {
        // The records bound an output at 4,000 characters and a definition at 32 steps, so a real instance stays
        // far inside the column; the check is a backstop, tried here with a small limit.
        StepRecord[] steps = [Step("reserve", Json("""{"v":"FLOW-DATA-SENTINEL-6b2e €"}""")), Step("charge", null)];
        var size = System.Text.Encoding.UTF8.GetByteCount(StepsJson.Write(steps));

        var refused = Assert.Throws<ArgumentException>(() => StepsJson.Write(steps, size - 1));

        Assert.Equal(524_288, StepsJson.MaxBytes);
        Assert.Equal(size, System.Text.Encoding.UTF8.GetByteCount(StepsJson.Write(steps, size)));
        Assert.Contains("524288", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("FLOW-DATA-SENTINEL-6b2e", refused.ToString(), StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose() => this.database.Dispose();

    private static JsonElement Nested(int depth) =>
        Json(string.Concat(Enumerable.Repeat("{\"a\":", depth - 1)) + "{}" + new string('}', depth - 1));

    private static IModel Design(FlowDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static string Describe(IProperty property) =>
        $"{property.GetColumnName()} {(Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType).Name} length={property.GetMaxLength()} fixed={property.IsFixedLength() == true} unicode={property.IsUnicode()} null={property.IsNullable}";
}
