using System.Globalization;
using eQuantic.Mapper;
using eQuantic.Payment.Cielo.V3.Models;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Results;

namespace eQuantic.Payment.Cielo.V3.Mapping;

/// <summary>
/// Maps the flat void response (<c>PUT /1/sales/{id}/void</c>) to the unified <see cref="Refund"/>. Cielo uses the
/// void endpoint for both cancellation (was authorized, status <c>10</c>) and refund (was captured, status <c>11</c>).
/// The customer has the money back in both. The response echoes no id/amount, so they come from the context.
/// </summary>
public sealed class CieloRefundMapper : IMapper<CieloReturnResponse, Refund, CieloReturnContext>
{
    public CieloReturnContext? Context { get; set; }

    public Refund? Map(CieloReturnResponse? source)
    {
        if (source is null)
        {
            return null;
        }

        return new Refund
        {
            Id = Context?.ChargeId ?? string.Empty,
            ChargeId = Context?.ChargeId ?? string.Empty,
            Amount = Context?.Amount,
            Status = CieloStatusMapper.RefundFromCode(source.Status),
            ProviderStatus = source.Status.ToString(CultureInfo.InvariantCulture),
        };
    }

    public Refund? Map(CieloReturnResponse? source, Refund? destination) => Map(source);
}
