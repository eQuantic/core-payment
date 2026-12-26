using eQuantic.Mapper;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Results;
using eQuantic.Payment.PagSeguro.Orders.Models;

namespace eQuantic.Payment.PagSeguro.Orders.Mapping;

/// <summary>
/// Maps a PagSeguro order to the unified <see cref="Charge"/>: its charge, or its QR code when it was asked for the way
/// now deprecated and nobody paid it yet. A PIX keeps the order's id as the unified <c>Charge.Id</c>, before and after
/// it is paid; a card or a boleto has the charge's own.
/// </summary>
public sealed class PagSeguroOrderMapper(IMapperFactory mapperFactory) : IMapper<PagSeguroOrderResponse, Charge>
{
    public Charge? Map(PagSeguroOrderResponse? source)
    {
        if (source is null)
        {
            return null;
        }

        var charge = source.Charges?.FirstOrDefault();
        if (charge is not null)
        {
            var context = new PagSeguroChargeContext
            {
                ChargeId = PagSeguroChargeMapper.FromType(charge.PaymentMethod?.Type) == PaymentMethodType.Pix ? source.Id : null,
            };
            return mapperFactory.GetMapper<PagSeguroChargeResponse, Charge, PagSeguroChargeContext>(context).Map(charge);
        }

        var qr = source.QrCodes?.FirstOrDefault() ?? source.QrCode?.FirstOrDefault();
        if (qr is null)
        {
            return null;
        }

        return new Charge
        {
            Id = source.Id,
            ReferenceId = source.ReferenceId,
            Status = PaymentStatus.Pending,
            ProviderStatus = "WAITING",
            Amount = Money.FromCents(qr.Amount?.Value ?? 0, qr.Amount?.Currency ?? Money.DefaultCurrency),
            Method = PaymentMethodType.Pix,
            CreatedAt = source.CreatedAt,
            Pix = new PixOutput
            {
                QrCode = qr.Text,
                QrCodeImageUrl = PagSeguroChargeMapper.FindLinkByRel(qr.Links, "QRCODE.PNG"),
                ExpiresAt = qr.ExpirationDate,
            },
        };
    }

    public Charge? Map(PagSeguroOrderResponse? source, Charge? destination) => Map(source);
}
