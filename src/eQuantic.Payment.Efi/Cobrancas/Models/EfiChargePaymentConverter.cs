using System.Text.Json;
using System.Text.Json.Serialization;

namespace eQuantic.Payment.Efi.Cobrancas.Models;

/// <summary>Reads a charge's <c>payment</c>, which Efí answers as the method's name or as an object.</summary>
public sealed class EfiChargePaymentConverter : JsonConverter<EfiChargePayment>
{
    public override EfiChargePayment? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.String
            ? new EfiChargePayment { Method = reader.GetString() }
            : JsonSerializer.Deserialize<EfiChargePayment>(ref reader, options);

    public override void Write(Utf8JsonWriter writer, EfiChargePayment value, JsonSerializerOptions options)
        => JsonSerializer.Serialize(writer, value, options);
}
