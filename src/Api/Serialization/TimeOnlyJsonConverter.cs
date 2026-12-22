using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Api.Serialization;

/// <summary>
/// US07 AC05: Accept local times with or without seconds and keep the standard JSON response format.
/// </summary>
public sealed class TimeOnlyJsonConverter : JsonConverter<TimeOnly>
{
    public override TimeOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var input = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        var format = input?.Length switch
        {
            5 => "HH:mm",
            8 => "HH:mm:ss",
            >= 10 and <= 16 => "HH:mm:ss.FFFFFFF",
            _ => null
        };
        if (format != null && TimeOnly.TryParseExact(input, format, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var time))
            return time;

        throw new JsonException("Enter a valid time in HH:mm or HH:mm:ss format (e.g. 09:30 or 09:30:00).");
    }

    public override void Write(Utf8JsonWriter writer, TimeOnly value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, JsonSerializerOptions.Default);
}
