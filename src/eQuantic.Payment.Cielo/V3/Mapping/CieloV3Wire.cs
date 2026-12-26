using eQuantic.Payment.Models;

namespace eQuantic.Payment.Cielo.V3.Mapping;

/// <summary>Wire-format conventions shared by the Cielo API 3.0 mappers.</summary>
internal static class CieloV3Wire
{
    /// <summary>Maps a unified payment method to the Cielo <c>Payment.Type</c> string.</summary>
    public static string ToPaymentType(PaymentMethodType method) => method switch
    {
        PaymentMethodType.CreditCard => "CreditCard",
        PaymentMethodType.DebitCard => "DebitCard",
        PaymentMethodType.Pix => "Pix",
        PaymentMethodType.Boleto => "Boleto",
        _ => throw new ArgumentOutOfRangeException(nameof(method)),
    };

    /// <summary>Maps a Cielo <c>Payment.Type</c> string to the unified payment method (defaults to credit card).</summary>
    public static PaymentMethodType FromPaymentType(string? type) => type?.ToUpperInvariant() switch
    {
        "CREDITCARD" => PaymentMethodType.CreditCard,
        "DEBITCARD" => PaymentMethodType.DebitCard,
        "PIX" => PaymentMethodType.Pix,
        "BOLETO" => PaymentMethodType.Boleto,
        _ => PaymentMethodType.CreditCard,
    };

    /// <summary>
    /// The card brand in the spelling Cielo documents, whatever the case it came in: other gateways say <c>visa</c> and
    /// <c>mastercard</c> where Cielo says <c>Visa</c> and <c>Master</c>. One it does not know goes as it came.
    /// </summary>
    public static string? ToBrand(string? brand) => brand?.Trim().ToLowerInvariant() switch
    {
        "visa" => "Visa",
        "master" or "mastercard" => "Master",
        "amex" or "american express" => "Amex",
        "elo" => "Elo",
        "aura" => "Aura",
        "jcb" => "JCB",
        "diners" or "diners club" => "Diners",
        "discover" => "Discover",
        "hipercard" => "Hipercard",
        _ => brand,
    };
}
