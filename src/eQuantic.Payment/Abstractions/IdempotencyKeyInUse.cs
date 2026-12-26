using eQuantic.Payment.Models;

namespace eQuantic.Payment.Abstractions;

/// <summary>
/// The answer a provider gives to a retry its gateway refuses because the first request under the same
/// <c>IdempotencyKey</c> is still running: a failed <see cref="PaymentResponse{T}"/> with <see cref="Code"/>. What became
/// of the first request is not known yet, so the consumer retries with the same key, and never with a new one. Stripe
/// refuses the same case with this same code, in its own words.
/// </summary>
public static class IdempotencyKeyInUse
{
    public const string Code = "idempotency_key_in_use";

    /// <summary>The refusal by <paramref name="provider"/>, with the HTTP status and the body the gateway answered.</summary>
    public static PaymentResponse<T> Refuse<T>(ProviderInfo provider, int httpStatusCode, string? rawResponse)
        => PaymentResponse<T>.Fail(
            provider,
            new PaymentError
            {
                Code = Code,
                Message = $"The first request with this IdempotencyKey is still running on '{provider.Key}'. Retry in a moment with the same key: a new one could act twice.",
                HttpStatusCode = httpStatusCode,
            },
            rawResponse);
}
