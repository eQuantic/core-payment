using eQuantic.Payment.Models;

namespace eQuantic.Payment.Abstractions;

/// <summary>
/// The answer a provider gives, before anything is sent, to a request without something its gateway requires in every
/// case: a failed <see cref="PaymentResponse{T}"/> with <see cref="Code"/>, never an exception.
/// </summary>
public static class MissingPaymentData
{
    public const string Code = "payment_data_missing";

    /// <summary>The first of <paramref name="required"/> with no value, or null when each has one. A blank text is no value.</summary>
    public static string? First(params (object? Value, string Part)[] required)
    {
        foreach (var (value, part) in required)
        {
            if (value is null or "" || (value is string text && string.IsNullOrWhiteSpace(text)))
            {
                return part;
            }
        }

        return null;
    }

    /// <summary>
    /// The refusal of a request that lacks <paramref name="part"/>, the property to fill in
    /// (<c>CreateChargeRequest.CustomerIpAddress</c>), which <paramref name="provider"/> needs for
    /// <paramref name="purpose"/> (<c>to charge a card</c>).
    /// </summary>
    public static PaymentResponse<T> Refuse<T>(ProviderInfo provider, string part, string purpose)
        => PaymentResponse<T>.Fail(provider, new PaymentError
        {
            Code = Code,
            Message = $"Provider '{provider.Key}' needs {part} {purpose}.",
        });
}
