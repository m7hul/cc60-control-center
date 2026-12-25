using System.Text.Json;
using System.Text.Json.Serialization;

namespace CC60.Core.Lighting;

public sealed class SequenceStep
{
    public string Color { get; set; } = "ffffff";
    public int DurationMs { get; set; } = 600;

    public SequenceStep()
    {
    }

    public SequenceStep(string color, int durationMs)
    {
        Color = color;
        DurationMs = durationMs;
    }

    public SequenceStep Clone() => new(Color, DurationMs);
}

/// <summary>
/// Serializes the shared sequence format: an array of [color, duration_ms]
/// two-item arrays.
/// </summary>
public sealed class SequenceStepListJsonConverter : JsonConverter<List<SequenceStep>>
{
    public override List<SequenceStep> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("sequence must be an array");
        }

        var steps = new List<SequenceStep>();

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                return steps;
            }

            if (reader.TokenType != JsonTokenType.StartArray)
            {
                throw new JsonException("each sequence step must be [color, duration_ms]");
            }

            if (!reader.Read() || reader.TokenType != JsonTokenType.String)
            {
                throw new JsonException("sequence step colour must be a string");
            }

            string color = reader.GetString() ?? throw new JsonException("sequence step colour must be RRGGBB");

            if (!reader.Read() || reader.TokenType != JsonTokenType.Number)
            {
                throw new JsonException("sequence step duration must be an integer");
            }

            int duration = reader.GetInt32();

            if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
            {
                throw new JsonException("sequence step must contain exactly two items");
            }

            steps.Add(new SequenceStep(color, duration));
        }

        throw new JsonException("unterminated sequence array");
    }

    public override void Write(Utf8JsonWriter writer, List<SequenceStep> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (SequenceStep step in value)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(step.Color);
            writer.WriteNumberValue(step.DurationMs);
            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }
}
