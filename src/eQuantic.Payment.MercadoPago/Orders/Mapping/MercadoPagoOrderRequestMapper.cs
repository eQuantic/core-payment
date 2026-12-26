using System.Xml;
using eQuantic.Mapper;
using eQuantic.Payment.MercadoPago.Orders.Models;
using eQuantic.Payment.MercadoPago.Payments.Models;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;

namespace eQuantic.Payment.MercadoPago.Orders.Mapping;

/// <summary>Maps the unified <see cref="CreateChargeRequest"/> to a Mercado Pago Orders API request.</summary>
public sealed class MercadoPagoOrderRequestMapper : IMapper<CreateChargeRequest, MercadoPagoOrderRequest>
{
    /// <summary>The most characters the API takes in an order's external reference.</summary>
    private const int ExternalReferenceLength = 64;

    public MercadoPagoOrderRequest? Map(CreateChargeRequest? source)
    {
        if (source is null)
        {
            return null;
        }

        var amount = MercadoPagoOrderWire.ToAmount(source.Amount.Amount);
        var (methodId, methodType) = MercadoPagoOrderWire.ToPaymentMethod(source.Method, source.Card?.Brand);

        var payment = new MercadoPagoOrderPaymentRequest
        {
            Amount = amount,
            PaymentMethod = new MercadoPagoOrderPaymentMethodRequest { Id = methodId, Type = methodType },
        };

        switch (source.Method)
        {
            case PaymentMethodType.CreditCard:
            case PaymentMethodType.DebitCard:
                payment.PaymentMethod.Token = source.Card?.Token;
                payment.PaymentMethod.Installments = source.Card?.Installments ?? 1;
                break;

            case PaymentMethodType.Pix:
                payment.ExpirationTime = XmlConvert.ToString(source.Pix?.ExpiresIn ?? TimeSpan.FromHours(1));
                break;

            case PaymentMethodType.Boleto:
                payment.ExpirationTime = source.Boleto?.DueDate is { } due ? DaysUntil(due, source.AttemptedAt) : null;
                break;
        }

        return new MercadoPagoOrderRequest
        {
            Type = "online",
            TotalAmount = amount,
            ExternalReference = ToExternalReference(source),
            ProcessingMode = "automatic",
            CaptureMode = source.Capture ? "automatic" : "manual",
            Description = source.Description,
            Transactions = new MercadoPagoOrderTransactionsRequest { Payments = [payment] },
            Payer = MapPayer(source.Customer),
        };
    }

    public MercadoPagoOrderRequest? Map(CreateChargeRequest? source, MercadoPagoOrderRequest? destination) => Map(source);

    /// <summary>
    /// The days from the attempt to the due date, both in Brazil, so a retry sends what the first try sent. The API's
    /// limits (1 to 30 days) are its own to enforce.
    /// </summary>
    private static string DaysUntil(DateOnly due, DateTimeOffset? attemptedAt)
    {
        var today = DateOnly.FromDateTime((attemptedAt ?? DateTimeOffset.UtcNow).ToOffset(MercadoPagoConventions.BrazilOffset).DateTime);
        return XmlConvert.ToString(TimeSpan.FromDays(due.DayNumber - today.DayNumber));
    }

    /// <summary>
    /// The API requires a reference on every order. With none in the request, the idempotency key gives it, so a retry
    /// repeats it; with no key either, a fresh one does.
    /// </summary>
    private static string ToExternalReference(CreateChargeRequest source)
    {
        if (!string.IsNullOrWhiteSpace(source.ReferenceId))
        {
            return source.ReferenceId;
        }

        if (string.IsNullOrWhiteSpace(source.IdempotencyKey))
        {
            return Guid.NewGuid().ToString();
        }

        var key = source.IdempotencyKey;
        return string.Concat(key.Take(ExternalReferenceLength).Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-'));
    }

    private static MercadoPagoOrderPayerRequest? MapPayer(CustomerRequest? customer)
    {
        if (customer is null)
        {
            return null;
        }

        var (first, last) = MercadoPagoConventions.SplitName(customer.Name);
        return new MercadoPagoOrderPayerRequest
        {
            Email = customer.Email,
            FirstName = first,
            LastName = last,
            Identification = MercadoPagoConventions.ToIdentification(customer),
            Phone = MercadoPagoConventions.ToPhone(customer.Phone),
            Address = customer.Address is { } a
                ? new MercadoPagoOrderAddress
                {
                    ZipCode = a.ZipCode,
                    StreetName = a.Street,
                    StreetNumber = a.NumberOrNone,
                    Neighborhood = a.Neighborhood,
                    State = a.State,
                    City = a.City,
                    Complement = a.Line2,
                }
                : null,
        };
    }
}
