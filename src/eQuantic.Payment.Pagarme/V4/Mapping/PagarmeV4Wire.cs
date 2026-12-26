using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;

namespace eQuantic.Payment.Pagarme.V4.Mapping;

/// <summary>Wire-format conventions shared by the Pagar.me v4 (legacy) mappers.</summary>
internal static class PagarmeV4Wire
{
    public static string ToPaymentMethod(PaymentMethodType method) => method switch
    {
        PaymentMethodType.CreditCard => "credit_card",
        PaymentMethodType.DebitCard => "debit_card",
        PaymentMethodType.Pix => "pix",
        PaymentMethodType.Boleto => "boleto",
        _ => throw new ArgumentOutOfRangeException(nameof(method)),
    };

    public static PaymentMethodType FromPaymentMethod(string? method) => method?.ToLowerInvariant() switch
    {
        "credit_card" => PaymentMethodType.CreditCard,
        "debit_card" => PaymentMethodType.DebitCard,
        "pix" => PaymentMethodType.Pix,
        "boleto" => PaymentMethodType.Boleto,
        _ => PaymentMethodType.CreditCard,
    };

    /// <summary>
    /// The number with its country code, as <c>+5511999998888</c>: a Brazilian one, area code and number, may come without.
    /// </summary>
    public static string? ToPhoneNumber(string? phone)
    {
        var digits = phone is null ? null : new string(phone.Where(char.IsAsciiDigit).ToArray());
        return digits switch
        {
            null or "" => null,
            { Length: 10 or 11 } when !phone!.TrimStart().StartsWith('+') => $"+55{digits}",
            _ => $"+{digits}",
        };
    }

    /// <summary>The customer's country as Pagar.me takes it, two letters in lower case.</summary>
    public static string ToCountry(AddressRequest? address)
        => string.IsNullOrWhiteSpace(address?.Country) ? "br" : address.Country.Trim().ToLowerInvariant();

    /// <summary>Formats an expiration as the legacy <c>MMYY</c> string.</summary>
    public static string ToExpirationDate(int month, int year) => $"{month:D2}{year % 100:D2}";
}
