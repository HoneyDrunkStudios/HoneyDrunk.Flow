using System.Text.Json;
using Xunit;

namespace HoneyDrunk.Flow.Abstractions.Tests;

/// <summary>A payload that only a lenient parse accepted is refused for what it is, not as too deep.</summary>
public sealed class PayloadStrictnessTests
{
    /// <summary>A payload parsed with a trailing comma or a comment is refused as not strict JSON.</summary>
    /// <param name="json">The lenient JSON text.</param>
    [Theory]
    [InlineData("{\"a\":1,}")]
    [InlineData("{\"a\":1 /* note */}")]
    public void A_leniently_parsed_payload_is_refused_as_not_strict_json(string json)
    {
        var options = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
        using var document = JsonDocument.Parse(json, options);
        var lenient = document.RootElement.Clone();

        var refusal = Assert.ThrowsAny<ArgumentException>(() => new WorkflowStart("order:42", lenient, "corr-1"));

        Assert.Equal("Input", refusal.ParamName);
        Assert.Contains("strict JSON", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("nest", refusal.Message, StringComparison.Ordinal);
    }
}
