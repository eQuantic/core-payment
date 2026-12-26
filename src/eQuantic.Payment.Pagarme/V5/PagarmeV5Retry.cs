using System.Net;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Http;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Results;
using eQuantic.Payment.Pagarme.V5.Models;

namespace eQuantic.Payment.Pagarme.V5;

/// <summary>
/// Reads an answer to a request that carried an <c>IdempotencyKey</c>. Pagar.me answers a repeated key with what the first
/// request made, whatever the second one asks, and says nothing about it, so the answer is compared with the request.
/// Only what the answer cannot say of this request is a difference: a consumer told that the key was reused sends a new
/// one, and would act twice if it was not.
/// </summary>
internal static class PagarmeV5Retry
{
    /// <summary>The most characters Pagar.me takes in an order's code. What becomes of a longer one is not documented.</summary>
    private const int CodeLength = 52;

    /// <summary>Whether <paramref name="idempotencyKey"/> is one: a blank key is none.</summary>
    public static bool IsKey(string? idempotencyKey) => !string.IsNullOrWhiteSpace(idempotencyKey);

    /// <summary>The failure a create is answered with because of its key, or null when there is none.</summary>
    public static PaymentResponse<Charge>? RefusalOfCreate(ProviderInfo info, string? idempotencyKey, V5OrderRequest asked, ApiResult<V5OrderResponse> result)
        => Refusal<Charge, V5OrderResponse>(info, idempotencyKey, result, made =>
            IsCharge(made) ? "request"
            : IsAnotherOrder(asked, made) ? "charge"
            : null);

    /// <summary>The failure a capture is answered with because of its key, or null when there is none.</summary>
    public static PaymentResponse<Charge>? RefusalOfCapture(ProviderInfo info, string? idempotencyKey, string chargeId, Money? amount, ApiResult<V5ChargeResponse> result)
        => Refusal<Charge, V5ChargeResponse>(info, idempotencyKey, result, made =>
            IsAnotherCharge(chargeId, made) ? "request"
            : IsLess(made.PaidAmount, amount?.AmountInCents ?? made.Amount) ? "capture"
            : null);

    /// <summary>The failure a cancel is answered with because of its key, or null when there is none.</summary>
    public static PaymentResponse<Charge>? RefusalOfCancel(ProviderInfo info, string? idempotencyKey, string chargeId, ApiResult<V5ChargeResponse> result)
        => Refusal<Charge, V5ChargeResponse>(info, idempotencyKey, result, made =>
            IsAnotherCharge(chargeId, made) || IsCapture(made) || (IsFinished(made) && IsLess(made.CanceledAmount, Whole(made))) ? "request" : null);

    /// <summary>The failure a refund is answered with because of its key, or null when there is none.</summary>
    public static PaymentResponse<Refund>? RefusalOfRefund(ProviderInfo info, string? idempotencyKey, string chargeId, Money? amount, ApiResult<V5ChargeResponse> result)
        => Refusal<Refund, V5ChargeResponse>(info, idempotencyKey, result, made =>
            IsAnotherCharge(chargeId, made) || IsCapture(made) ? "request"

            // Until a refund is finished, what was canceled may be only what earlier ones canceled.
            : IsFinished(made) && IsLess(made.CanceledAmount, amount?.AmountInCents ?? Whole(made)) ? "refund"
            : null);

    private static PaymentResponse<T>? Refusal<T, TMade>(ProviderInfo info, string? idempotencyKey, ApiResult<TMade> result, Func<TMade, string?> madeAnother)
        where TMade : class
    {
        if (!IsKey(idempotencyKey))
        {
            return null;
        }

        if (result.StatusCode == (int)HttpStatusCode.Conflict)
        {
            return IdempotencyKeyInUse.Refuse<T>(info, result.StatusCode, result.RawBody);
        }

        return result is { IsSuccess: true, Data: { } made } && madeAnother(made) is { } another
            ? ReusedIdempotencyKey.Refuse<T>(info, another, result.RawBody)
            : null;
    }

    /// <summary>Whether what should be an order is a charge, which a capture, a cancel or a refund under the same key answered.</summary>
    private static bool IsCharge(V5OrderResponse made) => made.Id?.StartsWith("ch_", StringComparison.Ordinal) == true;

    /// <summary>A closed order cannot change after its creation, so what it says is what the first request asked.</summary>
    private static bool IsAnotherOrder(V5OrderRequest asked, V5OrderResponse made)
    {
        var charge = made.Charges?.FirstOrDefault();
        var amount = made.Amount > 0 ? made.Amount : charge?.Amount ?? 0;

        return (amount > 0 && amount != asked.Items.Sum(item => item.Amount * item.Quantity))
            || AreOther(charge?.PaymentMethod, asked.Payments[0].PaymentMethod)
            || (asked.Code?.Length <= CodeLength && AreOther(made.Code, asked.Code))
            || AreOther(made.Customer?.Id, asked.CustomerId)

            // Pagar.me tells customers apart by their e-mail. Their other data can be changed by a later request.
            || AreOther(made.Customer?.Email, asked.Customer?.Email);
    }

    /// <summary>An order, which a create under the same key made, has an id of its own too.</summary>
    private static bool IsAnotherCharge(string chargeId, V5ChargeResponse made) => AreOther(made.Id, chargeId);

    /// <summary>
    /// Whether what should be a cancel or a refund is the capture that the same key made: the charge's last transaction
    /// captured it, and nothing in the charge says that money went back or is going back. The other way around is no
    /// difference, since a charge that a key captured can be given back before its capture is retried.
    /// </summary>
    private static bool IsCapture(V5ChargeResponse made)
        => made.CanceledAmount is null or 0
            && made.LastTransaction?.Status?.ToLowerInvariant() is "captured" or "partial_capture"
            && PagarmeStatusMapper.RefundFromV5(made.Status, made.LastTransaction?.Status) == PaymentStatus.Unknown;

    private static bool IsFinished(V5ChargeResponse made)
        => PagarmeStatusMapper.RefundFromV5(made.Status, made.LastTransaction?.Status) == PaymentStatus.Refunded;

    /// <summary>
    /// What a cancel or a refund with no amount gives back: the charge, or what was captured of it. A boleto can be paid for
    /// more than its charge.
    /// </summary>
    private static long Whole(V5ChargeResponse made) => made.PaidAmount is > 0 and { } paid ? Math.Min(paid, made.Amount) : made.Amount;

    private static bool IsLess(long? made, long asked) => made > 0 && made < asked;

    /// <summary>Whether both are given and are not the same text. Pagar.me's own reference writes <c>pix</c> and <c>Pix</c>.</summary>
    private static bool AreOther(string? made, string? asked)
        => !string.IsNullOrWhiteSpace(made)
            && !string.IsNullOrWhiteSpace(asked)
            && !string.Equals(made.Trim(), asked.Trim(), StringComparison.OrdinalIgnoreCase);
}
