using System.Globalization;
using eQuantic.Mapper;
using eQuantic.Payment.Cielo.V3.Models;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;

namespace eQuantic.Payment.Cielo.V3.Mapping;

/// <summary>
/// Maps the unified <see cref="CreateChargeRequest"/> to a Cielo create-sale request. Card data goes into
/// <c>Payment.CreditCard</c>/<c>Payment.DebitCard</c>; PIX and boleto are expressed via <c>Payment.Type</c>.
/// </summary>
public sealed class CieloSaleRequestMapper : IMapper<CreateChargeRequest, CieloSaleRequest, CieloSaleContext>
{
    /// <summary>The most characters in a boleto's instructions.</summary>
    private const int InstructionsLength = 255;

    public CieloSaleContext? Context { get; set; }

    public CieloSaleRequest? Map(CreateChargeRequest? source)
    {
        if (source is null)
        {
            return null;
        }

        var payment = new CieloPaymentRequest
        {
            Type = CieloV3Wire.ToPaymentType(source.Method),
            Amount = source.Amount.AmountInCents,
        };

        switch (source.Method)
        {
            case PaymentMethodType.CreditCard:
                payment.Installments = source.Card?.Installments ?? 1;
                payment.Capture = source.Capture;
                payment.SoftDescriptor = ToSoftDescriptor(source.Description);
                payment.CreditCard = MapCard(source.Card);
                MapAuthentication(source.Card?.Authentication, payment);
                break;

            case PaymentMethodType.DebitCard:
                payment.SoftDescriptor = ToSoftDescriptor(source.Description);
                payment.DebitCard = MapCard(source.Card);
                MapAuthentication(source.Card?.Authentication, payment);
                break;

            case PaymentMethodType.Boleto:
                payment.ExpirationDate = source.Boleto?.DueDate?.ToString("yyyy-MM-dd");
                payment.Instructions = source.Boleto?.Instructions is { Length: > InstructionsLength } instructions
                    ? instructions[..InstructionsLength]
                    : source.Boleto?.Instructions;
                payment.Provider = Context?.BoletoProvider;
                break;

            case PaymentMethodType.Pix:
                payment.Provider = Context?.PixProvider ?? CieloDefaults.PixProvider;
                payment.QrCode = new CieloQrCode { Expiration = (long)(source.Pix?.ExpiresIn ?? TimeSpan.FromHours(1)).TotalSeconds };
                break;
        }

        return new CieloSaleRequest
        {
            MerchantOrderId = string.IsNullOrWhiteSpace(source.ReferenceId)
                ? Guid.NewGuid().ToString("N")
                : source.ReferenceId,
            Customer = MapCustomer(source.Customer),
            Payment = payment,
        };
    }

    public CieloSaleRequest? Map(CreateChargeRequest? source, CieloSaleRequest? destination) => Map(source);

    private static CieloCardRequest? MapCard(CardDetails? card)
    {
        if (card is null)
        {
            return null;
        }

        // A token references a previously stored card; otherwise send the raw PAN fields.
        if (card.Token is { } token)
        {
            return new CieloCardRequest { CardToken = token, Brand = CieloV3Wire.ToBrand(card.Brand) };
        }

        return new CieloCardRequest
        {
            CardNumber = card.Number,
            Holder = card.HolderName,
            ExpirationDate = $"{card.ExpirationMonth:D2}/{card.ExpirationYear:D4}",
            SecurityCode = card.Cvv,
            Brand = CieloV3Wire.ToBrand(card.Brand),
        };
    }

    private static void MapAuthentication(CardAuthentication? authentication, CieloPaymentRequest payment)
    {
        if (authentication is not { HasResult: true })
        {
            return;
        }

        payment.Authenticate = true;
        payment.ExternalAuthentication = new CieloExternalAuthentication
        {
            Eci = int.TryParse(authentication.Eci, NumberStyles.None, CultureInfo.InvariantCulture, out var eci) ? eci : null,
            Cavv = authentication.Cavv,
            Xid = authentication.Xid,
            ReferenceID = authentication.Id,
            Version = authentication.Version,
        };
    }

    private static CieloCustomerRequest? MapCustomer(CustomerRequest? customer)
    {
        if (customer is null)
        {
            return null;
        }

        return new CieloCustomerRequest
        {
            Name = customer.Name,
            Email = customer.Email,
            Identity = customer.DocumentDigits,
            IdentityType = customer.DocumentType switch
            {
                DocumentType.Cpf => "CPF",
                DocumentType.Cnpj => "CNPJ",
                _ => null,
            },
            Address = customer.Address is { } address
                ? new CieloAddressRequest
                {
                    Street = address.Street,
                    Number = address.NumberOrNone,
                    Complement = address.Line2,
                    ZipCode = address.ZipCode,
                    District = address.Neighborhood,
                    City = address.City,
                    State = address.State,
                    Country = address.Country == "BR" ? "BRA" : address.Country,
                }
                : null,
        };
    }

    private static string? ToSoftDescriptor(string? description)
        => description is { Length: > 0 } d ? d[..Math.Min(13, d.Length)] : null;
}
