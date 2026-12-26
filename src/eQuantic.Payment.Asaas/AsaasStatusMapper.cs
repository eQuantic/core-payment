using eQuantic.Payment.Models;

namespace eQuantic.Payment.Asaas;

/// <summary>
/// Maps Asaas payment status strings to the unified <see cref="PaymentStatus"/>. Unrecognized values fall back to
/// <see cref="PaymentStatus.Unknown"/> so a future/unseen Asaas status never breaks the mapping.
/// </summary>
internal static class AsaasStatusMapper
{
    public static PaymentStatus FromPayment(string? status) => status?.ToUpperInvariant() switch
    {
        "PENDING" => PaymentStatus.Pending,
        "AWAITING_RISK_ANALYSIS" => PaymentStatus.Processing,
        "AUTHORIZED" => PaymentStatus.Authorized,
        "CONFIRMED" => PaymentStatus.Paid,
        "RECEIVED" => PaymentStatus.Paid,
        "RECEIVED_IN_CASH" => PaymentStatus.Paid,
        "OVERDUE" => PaymentStatus.Pending,
        "DUNNING_REQUESTED" => PaymentStatus.Pending,
        "DUNNING_RECEIVED" => PaymentStatus.Paid,
        "REFUND_REQUESTED" => PaymentStatus.Processing,
        "REFUND_IN_PROGRESS" => PaymentStatus.Processing,
        "REFUNDED" => PaymentStatus.Refunded,
        "CHARGEBACK_REQUESTED" => PaymentStatus.Chargeback,
        "CHARGEBACK_DISPUTE" => PaymentStatus.Chargeback,
        "AWAITING_CHARGEBACK_REVERSAL" => PaymentStatus.Chargeback,
        _ => PaymentStatus.Unknown,
    };

    /// <summary>
    /// What became of a refund, from its own status in <c>payment.refunds[]</c>. An answer that lists none yet leaves it
    /// to the payment: one that is not <c>REFUNDED</c> is one whose refund Asaas took and has not finished.
    /// </summary>
    public static PaymentStatus FromRefund(string? refundStatus, string? paymentStatus) => refundStatus?.ToUpperInvariant() switch
    {
        "DONE" => PaymentStatus.Refunded,
        "CANCELLED" => PaymentStatus.Canceled,
        "PENDING" => PaymentStatus.Processing,
        { } awaiting when awaiting.StartsWith("AWAITING_", StringComparison.Ordinal) => PaymentStatus.Processing,
        null => string.Equals(paymentStatus, "REFUNDED", StringComparison.OrdinalIgnoreCase) ? PaymentStatus.Refunded : PaymentStatus.Processing,
        _ => PaymentStatus.Unknown,
    };
}
