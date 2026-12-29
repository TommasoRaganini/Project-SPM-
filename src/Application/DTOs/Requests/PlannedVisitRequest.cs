using System.Text.Json;
using System.Text.Json.Serialization;

namespace Application.DTOs.Requests;

public record PlannedVisitRequest(
    Guid ExperienceId,
    [property: JsonRequired, JsonConverter(typeof(PlannedDateTimeConverter))]
    DateTimeOffset PlannedDateTime);

/// <summary>
/// US12 AC01: Require an explicit offset so the server's local time zone cannot change a visit.
/// </summary>
public sealed class PlannedDateTimeConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && reader.TryGetDateTimeOffset(out var value))
        {
            var text = reader.GetString()!;
            if (text.EndsWith('Z') || (text.Length >= 22 && text[^6] is '+' or '-' && text[^3] == ':'))
                return value;
        }

        throw new JsonException("Provide a date and time with a UTC offset, e.g. 2030-06-15T15:00:00+02:00.");
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
