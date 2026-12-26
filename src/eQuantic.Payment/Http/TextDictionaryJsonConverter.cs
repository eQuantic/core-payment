using System.Text.Json;
using System.Text.Json.Serialization;

namespace eQuantic.Payment.Http;

/// <summary>
/// Reads a JSON object whose values may be anything into a dictionary of text, for the metadata gateways return: text as
/// it is, a number or a boolean as it is written, an object or an array as its JSON. A null has no text and is left out,
/// and a value that is not an object at all, as some gateways answer for no metadata, reads as null. Without it, a charge
/// the gateway has created would be lost to an exception over a number in its metadata.
/// </summary>
public sealed class TextDictionaryJsonConverter : JsonConverter<Dictionary<string, string>>
{
    public override Dictionary<string, string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var values = new Dictionary<string, string>();
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            values[property.Name] = property.Value.ValueKind == JsonValueKind.String
                ? property.Value.GetString()!
                : property.Value.GetRawText();
        }

        return values;
    }

    public override void Write(Utf8JsonWriter writer, Dictionary<string, string> value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var (key, text) in value)
        {
            writer.WriteString(key, text);
        }

        writer.WriteEndObject();
    }
}
