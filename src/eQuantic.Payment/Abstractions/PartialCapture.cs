using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Results;

namespace eQuantic.Payment.Abstractions;

/// <summary>
/// The answer a provider gives to a capture for less than was authorized when its gateway captures only the whole
/// amount: a failed <see cref="PaymentResponse{T}"/> with <see cref="UnsupportedCode"/>, and nothing captured. Capturing
/// the whole amount instead would charge the customer more than was asked.
/// </summary>
public static class PartialCapture
{
    public const string UnsupportedCode = "partial_capture_unsupported";

    /// <summary>The refusal by <paramref name="provider"/> of a capture of <paramref name="asked"/> out of <paramref name="authorized"/>.</summary>
    public static PaymentResponse<Charge> Refuse(ProviderInfo provider, Money asked, Money authorized)
        => PaymentResponse<Charge>.Fail(provider, new PaymentError
        {
            Code = UnsupportedCode,
            Message = $"Provider '{provider.Key}' captures only the whole authorized amount ({authorized}), and {asked} was asked.",
        });
}
