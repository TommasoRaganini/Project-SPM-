using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Application.DTOs.Requests;

public record PlannedVisitRequest(
    [property: JsonRequired]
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
        if (reader.TokenType == JsonTokenType.String)
        {
            var text = reader.GetString()!;
            var hasTime = text.Length >= 17 && text[10] is 'T' or 't';
            var hasUtcSuffix = hasTime && text[^1] is 'Z' or 'z';
            var hasExplicitOffset = hasTime && text.Length >= 22 && text[^6] is '+' or '-' && text[^3] == ':';

            if (hasUtcSuffix || hasExplicitOffset)
            {
                if (reader.TryGetDateTimeOffset(out var value))
                    return value;

                // Utf8JsonReader implements strict ISO 8601-1 (uppercase 'T'/'Z'); accept RFC 3339 lowercase 't'/'z'.
                if (text[10] == 't' || text[^1] == 'z')
                {
                    var normalized = string.Create(text.Length, text, static (span, src) =>
                    {
                        src.AsSpan().CopyTo(span);
                        if (span[10] == 't') span[10] = 'T';
                        if (span[^1] == 'z') span[^1] = 'Z';
                    });
                    var tempBytes = Encoding.UTF8.GetBytes($"\"{normalized}\"");
                    var tempReader = new Utf8JsonReader(tempBytes);
                    if (tempReader.Read() && tempReader.TryGetDateTimeOffset(out value))
                        return value;
                }
            }
        }

        throw new JsonException("Provide a date and time with a UTC offset, e.g. 2030-06-15T15:00:00+02:00.");
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
