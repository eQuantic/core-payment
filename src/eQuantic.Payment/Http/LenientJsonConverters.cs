using System.Text.Json;
using System.Text.Json.Serialization;

namespace eQuantic.Payment.Http;

/// <summary>
/// Reads into text a value a gateway writes sometimes as text and sometimes as a number, such as an id or a card's last
/// digits: a number or a boolean as it is written, an object or an array as its JSON.
/// </summary>
public sealed class LenientTextJsonConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }

        using var value = JsonDocument.ParseValue(ref reader);
        return value.RootElement.GetRawText();
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}

/// <summary>Reads a date a gateway may leave as an empty text, which is no date rather than an error.</summary>
public sealed class LenientDateJsonConverter : JsonConverter<DateTimeOffset?>
{
    public override DateTimeOffset? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.String && string.IsNullOrWhiteSpace(reader.GetString())
            ? null
            : reader.TokenType == JsonTokenType.Null ? null : reader.GetDateTimeOffset();

    public override void Write(Utf8JsonWriter writer, DateTimeOffset? value, JsonSerializerOptions options)
    {
        if (value is { } date)
        {
            writer.WriteStringValue(date);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}
