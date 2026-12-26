using eQuantic.Payment.Models;

namespace eQuantic.Payment.Abstractions;

/// <summary>
/// The answer a provider gives to an <c>IdempotencyKey</c> that already made something else, on a gateway that refuses
/// the repeated id without saying what differs, or answers it with what it first made: a failed
/// <see cref="PaymentResponse{T}"/> with <see cref="Code"/>, and nothing charged or refunded. A gateway that compares the
/// requests itself refuses with its own code.
/// </summary>
public static class ReusedIdempotencyKey
{
    public const string Code = "idempotency_key_reused";

    /// <summary>
    /// The refusal by <paramref name="provider"/> of a key that already made another <paramref name="made"/>
    /// (<c>charge</c>, <c>refund</c>), with what the gateway answered about it.
    /// </summary>
    public static PaymentResponse<T> Refuse<T>(ProviderInfo provider, string made, string? rawResponse)
        => PaymentResponse<T>.Fail(
            provider,
            new PaymentError
            {
                Code = Code,
                Message = $"The IdempotencyKey was already used on '{provider.Key}' for a {made} with other parameters. Reuse a key only to retry the same request.",
            },
            rawResponse);
}
