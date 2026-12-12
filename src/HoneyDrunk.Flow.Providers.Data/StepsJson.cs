using HoneyDrunk.Flow.Abstractions;
using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>
/// Writes the completed steps of an instance as one JSON array and reads them back. The property names are fixed
/// here, not taken from the public record by reflection, so renaming a record property cannot change stored data.
/// An output is written as the JSON object itself, and instants as round-trip ISO 8601 in UTC. Nothing here echoes
/// a stored or offered value in a message.
/// </summary>
internal static class StepsJson
{
    /// <summary>The most bytes, in UTF-8, the written text may take.</summary>
    internal const int MaxBytes = 524_288;

    /// <summary>
    /// The parse limit for stored text. A payload nests at most <see cref="FlowLimits.MaxPayloadDepth"/> levels and
    /// is stored inside a step object inside the steps array, so two more levels are needed; the rest is headroom
    /// so that a limit raised by a later contract version still reads what an earlier one stored.
    /// </summary>
    internal static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = FlowLimits.MaxPayloadDepth + 8 };

    private const string Name = "name";
    private const string ExecutionId = "executionId";
    private const string Output = "output";
    private const string CompletedAt = "completedAt";
    private const string CompensatedAt = "compensatedAt";
    private const string InstantFormat = "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fffffff'Z'";
    private const string Malformed = "The stored StepsJson column of a workflow instance is not the expected array of completed steps.";

    /// <summary>Writes the completed steps as JSON text.</summary>
    /// <param name="steps">The steps, in order.</param>
    /// <returns>The JSON text of an array.</returns>
    /// <exception cref="ArgumentException">The text would take more than <see cref="MaxBytes"/> bytes in UTF-8.</exception>
    internal static string Write(IReadOnlyList<StepRecord> steps) => Write(steps, MaxBytes);

    /// <summary>Writes the completed steps as JSON text, refusing text over a given size.</summary>
    /// <param name="steps">The steps, in order.</param>
    /// <param name="maxBytes">The most bytes, in UTF-8, the text may take.</param>
    /// <returns>The JSON text of an array.</returns>
    /// <exception cref="ArgumentException">The text would take more than <paramref name="maxBytes"/> bytes in UTF-8.</exception>
    internal static string Write(IReadOnlyList<StepRecord> steps, int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var step in steps)
            {
                writer.WriteStartObject();
                writer.WriteString(Name, step.Name);
                writer.WriteString(ExecutionId, step.ExecutionId);
                writer.WritePropertyName(Output);
                if (step.Output is { } output)
                {
                    writer.WriteRawValue(output.GetRawText(), skipInputValidation: true);
                }
                else
                {
                    writer.WriteNullValue();
                }

                writer.WriteString(CompletedAt, Instant(step.CompletedAt));
                if (step.CompensatedAt is { } compensatedAt)
                {
                    writer.WriteString(CompensatedAt, Instant(compensatedAt));
                }
                else
                {
                    writer.WriteNull(CompensatedAt);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return buffer.WrittenCount <= maxBytes
            ? Encoding.UTF8.GetString(buffer.WrittenSpan)
            : throw new ArgumentException("The completed steps take more bytes in UTF-8 than the StepsJson column allows (524288) and cannot be stored.", nameof(steps));
    }

    /// <summary>Reads the completed steps from stored JSON text.</summary>
    /// <param name="json">The stored text.</param>
    /// <returns>The steps, in order.</returns>
    /// <exception cref="InvalidOperationException">The text is not the expected shape; the message never repeats it.</exception>
    internal static IReadOnlyList<StepRecord> Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json, ParseOptions);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException(Malformed);
            }

            var steps = new List<StepRecord>(root.GetArrayLength());
            foreach (var item in root.EnumerateArray())
            {
                steps.Add(ReadStep(item));
            }

            return steps;
        }
        catch (Exception error) when (error is JsonException or ArgumentException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidOperationException(Malformed);
        }
    }

    private static StepRecord ReadStep(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || item.EnumerateObject().Count() != 5)
        {
            throw new InvalidOperationException(Malformed);
        }

        var output = item.GetProperty(Output);
        if (output.ValueKind is not (JsonValueKind.Null or JsonValueKind.Object))
        {
            throw new InvalidOperationException(Malformed);
        }

        var compensated = item.GetProperty(CompensatedAt);
        return new StepRecord(
            item.GetProperty(Name).GetString() ?? throw new InvalidOperationException(Malformed),
            item.GetProperty(ExecutionId).GetString() ?? throw new InvalidOperationException(Malformed),
            output.ValueKind == JsonValueKind.Null ? null : output.Clone(),
            ParseInstant(item.GetProperty(CompletedAt)),
            compensated.ValueKind == JsonValueKind.Null ? null : ParseInstant(compensated));
    }

    private static string Instant(DateTimeOffset instant) => instant.UtcDateTime.ToString(InstantFormat, CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseInstant(JsonElement element) =>
        element.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParseExact(element.GetString(), InstantFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var instant)
            ? instant
            : throw new InvalidOperationException(Malformed);
}
