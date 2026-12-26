using System.Globalization;
using eQuantic.Mapper;
using eQuantic.Payment.Cielo.V3.Models;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Results;

namespace eQuantic.Payment.Cielo.V3.Mapping;

/// <summary>
/// Maps the flat capture/void response to the unified <see cref="Charge"/>. That response carries only the
/// resulting status and acquirer codes, so the charge id and the amount come from the context.
/// </summary>
public sealed class CieloReturnMapper : IMapper<CieloReturnResponse, Charge, CieloReturnContext>
{
    public CieloReturnContext? Context { get; set; }

    public Charge? Map(CieloReturnResponse? source)
    {
        if (source is null)
        {
            return null;
        }

        return new Charge
        {
            Id = Context?.ChargeId ?? string.Empty,
            Status = Context is { IsVoid: true } && source.Status == 2
                ? PaymentStatus.Processing
                : CieloStatusMapper.FromCode(source.Status),
            ProviderStatus = source.Status.ToString(CultureInfo.InvariantCulture),
            Amount = Context?.Amount ?? Money.FromCents(0),
            Method = PaymentMethodType.CreditCard,
            Card = string.IsNullOrEmpty(source.AuthorizationCode)
                ? null
                : new CardOutput { AuthorizationCode = source.AuthorizationCode },
        };
    }

    public Charge? Map(CieloReturnResponse? source, Charge? destination) => Map(source);
}
