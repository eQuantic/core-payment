using System.Text.Json;
using System.Text.Json.Serialization;

namespace eQuantic.Payment.Http;

/// <summary>
/// How every gateway's JSON is written and read. Their references type the same field as text in one place and as a
/// number in another, so a value is read whichever way it comes: a charge the gateway has created is never lost to an
/// exception over how one of its fields was written.
/// </summary>
public static class GatewayJson
{
    /// <summary>The settings for a gateway that names its keys by <paramref name="naming"/>, or as the models do when null.</summary>
    public static JsonSerializerOptions Options(JsonNamingPolicy? naming) => new()
    {
        PropertyNamingPolicy = naming,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Converters = { new LenientTextJsonConverter(), new LenientDateJsonConverter(), new TextDictionaryJsonConverter() },
    };
}
