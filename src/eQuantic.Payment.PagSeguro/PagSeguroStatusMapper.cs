using eQuantic.Payment.Models;

namespace eQuantic.Payment.PagSeguro;

internal static class PagSeguroStatusMapper
{
    /// <summary>
    /// Maps a PagSeguro charge status to the unified enum. A charge refunded in part stays <c>PAID</c>, and
    /// <paramref name="refunded"/>, from its amount's summary, is what says so.
    /// </summary>
    public static PaymentStatus FromCharge(string? status, long refunded = 0) => status?.ToUpperInvariant() switch
    {
        "PAID" when refunded > 0 => PaymentStatus.PartiallyRefunded,
        "AUTHORIZED" => PaymentStatus.Authorized,
        "PAID" => PaymentStatus.Paid,
        "IN_ANALYSIS" => PaymentStatus.Processing,
        "DECLINED" => PaymentStatus.Failed,
        "CANCELED" => PaymentStatus.Canceled,
        "WAITING" => PaymentStatus.Pending,
        _ => PaymentStatus.Unknown,
    };

    /// <summary>
    /// What a cancel or refund (<c>POST /charges/{id}/cancel</c>) did with the money. PagBank answers <c>CANCELED</c>
    /// for a sale voided or refunded whole, and <c>PAID</c> with an amount refunded for a part of it.
    /// </summary>
    public static PaymentStatus Refund(string? status, long refunded) => status?.ToUpperInvariant() switch
    {
        "CANCELED" => PaymentStatus.Refunded,
        "DECLINED" => PaymentStatus.Failed,
        _ => refunded > 0 ? PaymentStatus.Refunded : PaymentStatus.Processing,
    };
}
