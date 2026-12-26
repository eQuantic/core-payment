using eQuantic.Payment.Models;

namespace eQuantic.Payment.Cielo;

/// <summary>Maps Cielo's numeric <c>Payment.Status</c> to the unified <see cref="PaymentStatus"/>.</summary>
internal static class CieloStatusMapper
{
    /// <summary>
    /// Maps a Cielo numeric status code to the unified enum. Codes are sparse (0,1,2,3,10,11,12,13,20);
    /// unknown values fall back to <see cref="PaymentStatus.Unknown"/>.
    /// </summary>
    public static PaymentStatus FromCode(int status) => status switch
    {
        0 => PaymentStatus.Pending,        // NotFinished
        1 => PaymentStatus.Authorized,     // Authorized
        2 => PaymentStatus.Paid,           // PaymentConfirmed
        3 => PaymentStatus.Failed,         // Denied
        10 => PaymentStatus.Canceled,      // Voided
        11 => PaymentStatus.Refunded,      // Refunded
        12 => PaymentStatus.Pending,       // Pending
        13 => PaymentStatus.Failed,        // Aborted
        20 => PaymentStatus.Pending,       // Scheduled
        _ => PaymentStatus.Unknown,
    };

    /// <summary>
    /// The status of a boleto, whose first two codes do not mean what they mean on a card: <c>1</c> is one issued and
    /// waiting to be paid, and <c>0</c> one the bank did not issue.
    /// </summary>
    public static PaymentStatus FromBoletoCode(int status) => status switch
    {
        0 => PaymentStatus.Failed,
        1 => PaymentStatus.Pending,
        _ => FromCode(status),
    };

    /// <summary>
    /// What a void (<c>PUT /1/sales/{id}/void</c>) did with the money. Cielo voids a sale of the same day (<c>10</c>)
    /// and refunds an older one (<c>11</c>); a Pix refund is only scheduled by the answer, which repeats the paid
    /// sale's <c>2</c>.
    /// </summary>
    public static PaymentStatus RefundFromCode(int status) => status switch
    {
        10 or 11 => PaymentStatus.Refunded,
        2 or 12 => PaymentStatus.Processing,
        3 or 13 => PaymentStatus.Failed,
        _ => PaymentStatus.Unknown,
    };
}
