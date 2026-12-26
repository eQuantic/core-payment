using eQuantic.Mapper;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Results;
using eQuantic.Payment.PagSeguro.Orders.Models;

namespace eQuantic.Payment.PagSeguro.Orders.Mapping;

/// <summary>
/// Maps the charge returned by a cancel/refund (<c>POST /charges/{id}/cancel</c>) to the unified <see cref="Refund"/>.
/// </summary>
public sealed class PagSeguroRefundMapper : IMapper<PagSeguroChargeResponse, Refund, PagSeguroChargeContext>
{
    public PagSeguroChargeContext? Context { get; set; }

    public Refund? Map(PagSeguroChargeResponse? source)
    {
        if (source is null)
        {
            return null;
        }

        var total = source.Amount?.Value ?? 0;
        var refunded = source.Amount?.Summary?.Refunded ?? 0;

        return new Refund
        {
            Id = source.Id,
            ChargeId = Context?.ChargeId ?? source.Id,
            Amount = Context?.Amount ?? Money.FromCents(refunded > 0 ? refunded : total, source.Amount?.Currency ?? Money.DefaultCurrency),
            Status = PagSeguroStatusMapper.Refund(source.Status, refunded),
            ProviderStatus = source.Status,
            CreatedAt = source.PaidAt ?? source.CreatedAt,
        };
    }

    public Refund? Map(PagSeguroChargeResponse? source, Refund? destination) => Map(source);
}
