using eQuantic.Payment.Models;

namespace eQuantic.Payment.Cielo.V3.Mapping;

/// <summary>What the caller of a capture or a void knows and its flat answer does not repeat.</summary>
public sealed class CieloReturnContext
{
    public required string ChargeId { get; init; }

    /// <summary>The amount captured or refunded, when one was given.</summary>
    public Money? Amount { get; init; }

    /// <summary>Whether the answer is to a void, where a paid sale's <c>2</c> means a refund on its way.</summary>
    public bool IsVoid { get; init; }
}
