using System.Text.Json;
using System.Text.Json.Serialization;

namespace eQuantic.Payment.PagSeguro.Orders.Models;

/// <summary>Reads a field PagBank answers with as one object in one place and as a list in another (<c>qr_code</c>) into a list.</summary>
public sealed class OneOrManyJsonConverter<T> : JsonConverter<List<T>>
{
    public override List<T>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var many = new List<T>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (JsonSerializer.Deserialize<T>(ref reader, options) is { } item)
                {
                    many.Add(item);
                }
            }

            return many;
        }

        return JsonSerializer.Deserialize<T>(ref reader, options) is { } one ? [one] : null;
    }

    public override void Write(Utf8JsonWriter writer, List<T> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var item in value)
        {
            JsonSerializer.Serialize(writer, item, options);
        }

        writer.WriteEndArray();
    }
}
