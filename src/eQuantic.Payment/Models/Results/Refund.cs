namespace eQuantic.Payment.Models.Results;

/// <summary>Unified refund, regardless of provider or API version.</summary>
public sealed class Refund
{
    /// <summary>Provider refund id, when the provider issues one (Stripe <c>re_xxx</c>); otherwise the charge id.</summary>
    public required string Id { get; init; }

    public required string ChargeId { get; init; }

    public Money? Amount { get; init; }

    /// <summary>
    /// What became of the refund, the same on every gateway: <see cref="PaymentStatus.Refunded"/> once the customer has
    /// the money back, all of it or a part, whether the gateway returned it or voided the sale;
    /// <see cref="PaymentStatus.Processing"/> while the gateway has accepted it and not finished;
    /// <see cref="PaymentStatus.Failed"/> when it was refused; <see cref="PaymentStatus.Canceled"/> when the refund
    /// itself was canceled. That only a part was refunded is in <see cref="Amount"/> and in the charge's own status.
    /// </summary>
    public PaymentStatus Status { get; init; }

    /// <summary>Provider's original status string, before normalization.</summary>
    public string? ProviderStatus { get; init; }

    public DateTimeOffset? CreatedAt { get; init; }
}
