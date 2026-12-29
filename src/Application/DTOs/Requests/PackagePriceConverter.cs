using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Application.DTOs.Requests;

/// <summary>
/// US09 AC02: Let domain validation report the maximum even for a non-numeric price.
/// </summary>
public sealed class PackagePriceConverter : JsonConverter<decimal?>
{
    public override decimal? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetDecimal(out var price))
            return price;

        if (reader.TokenType == JsonTokenType.String &&
            decimal.TryParse(reader.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out price))
            return price;

        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, decimal? value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, JsonSerializerOptions.Default);
}
