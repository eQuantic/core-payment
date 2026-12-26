using System.Globalization;
using eQuantic.Mapper;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Efi.Cobrancas.Models;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Models.Results;

namespace eQuantic.Payment.Efi.Cobrancas.Mapping;

/// <summary>Maps the unified <see cref="CreateChargeRequest"/> to an Efí Cobranças one-step request (boleto or card).</summary>
public sealed class EfiOneStepRequestMapper : IMapper<CreateChargeRequest, EfiOneStepRequest>
{
    /// <summary>The most lines in a boleto's message, and characters in each.</summary>
    private const int MessageLines = 4, MessageLineLength = 100;

    public EfiOneStepRequest? Map(CreateChargeRequest? source)
    {
        if (source is null)
        {
            return null;
        }

        var request = new EfiOneStepRequest
        {
            Items =
            [
                new EfiItem { Name = source.Description ?? "Charge", Value = source.Amount.AmountInCents, Amount = 1 },
            ],
            Metadata = source.ReferenceId is { } r ? new EfiMetadata { CustomId = r } : null,
            Payment = new EfiPaymentRequest(),
        };

        var customer = MapCustomer(source.Customer);

        if (source.Method == PaymentMethodType.Boleto)
        {
            var due = source.Boleto?.DueDate ?? DateOnly.FromDateTime((source.AttemptedAt ?? DateTimeOffset.UtcNow).UtcDateTime).AddDays(3);
            request.Payment.BankingBillet = new EfiBankingBillet
            {
                ExpireAt = due.ToString("yyyy-MM-dd"),
                Customer = customer,
                Message = TextLines.Wrap(source.Boleto?.Instructions, MessageLineLength, MessageLines) is { Count: > 0 } lines
                    ? string.Join('\n', lines)
                    : null,
            };
        }
        else
        {
            request.Payment.CreditCard = new EfiCreditCard
            {
                PaymentToken = source.Card?.Token ?? string.Empty,
                Installments = source.Card?.Installments ?? 1,
                Customer = customer,
                BillingAddress = MapAddress(source.Customer?.Address),
            };
        }

        return request;
    }

    public EfiOneStepRequest? Map(CreateChargeRequest? source, EfiOneStepRequest? destination) => Map(source);

    private static EfiCobrancasCustomer MapCustomer(CustomerRequest? customer)
    {
        if (customer is null)
        {
            return new EfiCobrancasCustomer();
        }

        var result = new EfiCobrancasCustomer
        {
            Email = customer.Email,
            PhoneNumber = MapPhone(customer.Phone),
            Address = MapAddress(customer.Address),
        };

        if (customer.DocumentType == DocumentType.Cnpj)
        {
            result.JuridicalPerson = new EfiJuridicalPerson { CorporateName = customer.Name, Cnpj = customer.DocumentDigits };
        }
        else
        {
            result.Name = customer.Name;
            result.Cpf = customer.DocumentDigits;
        }

        return result;
    }

    /// <summary>Area code and number, without the country's code, which Efí does not take.</summary>
    private static string? MapPhone(string? phone)
    {
        var digits = phone is null ? null : new string(phone.Where(char.IsDigit).ToArray());
        return digits is { Length: > 11 } && digits.StartsWith("55", StringComparison.Ordinal) ? digits[2..] : digits;
    }

    private static EfiCobrancasAddress? MapAddress(AddressRequest? address)
        => address is null
            ? null
            : new EfiCobrancasAddress
            {
                Street = address.Street,
                Number = address.NumberOrNone,
                Neighborhood = address.Neighborhood,
                Complement = address.Line2,
                City = address.City,
                State = address.State,
                Zipcode = new string((address.ZipCode ?? string.Empty).Where(char.IsDigit).ToArray()),
            };
}

/// <summary>Maps an Efí Cobranças charge to the unified <see cref="Charge"/>.</summary>
public sealed class EfiCobrancasChargeMapper : IMapper<EfiChargeData, Charge>
{
    public Charge? Map(EfiChargeData? source)
    {
        if (source is null)
        {
            return null;
        }

        // A creation answers the boleto and the card's installments beside the charge; a read, inside its payment.
        var billet = source.Payment?.BankingBillet;
        var pdf = source.Pdf?.Charge ?? billet?.Pdf?.Charge;
        var page = source.BilletLink ?? source.Link ?? billet?.Link;
        var card = source.Payment?.CreditCard;
        var line = source.Barcode ?? billet?.Barcode;
        var installments = source.Installments ?? card?.Installments;

        var method = source.Payment?.Method?.ToLowerInvariant() switch
        {
            "banking_billet" => PaymentMethodType.Boleto,
            "credit_card" => PaymentMethodType.CreditCard,
            _ => PaymentMethodType.Boleto,
        };

        return new Charge
        {
            Id = source.ChargeId.ToString(CultureInfo.InvariantCulture),
            ReferenceId = source.CustomId,
            Status = EfiStatusMapper.FromCobrancas(source.Status),
            ProviderStatus = source.Status,
            Amount = Money.FromCents(source.Total),
            Method = method,
            CreatedAt = ParseCreatedAt(source.CreatedAt),
            Boleto = method == PaymentMethodType.Boleto
                ? new BoletoOutput
                {
                    Barcode = line,
                    DigitableLine = line,
                    Url = pdf ?? page,
                    PdfUrl = pdf,
                    HostedUrl = page,
                    DueDate = ParseDate(source.ExpireAt ?? billet?.ExpireAt),
                }
                : null,
            Card = method == PaymentMethodType.CreditCard
                ? new CardOutput
                {
                    Last4 = card?.Mask is { Length: >= 4 } mask ? mask[^4..] : null,
                    Installments = installments is null or <= 0 ? 1 : installments.Value,
                }
                : null,
        };
    }

    public Charge? Map(EfiChargeData? source, Charge? destination) => Map(source);

    private static DateOnly? ParseDate(string? date)
        => DateOnly.TryParse(date, CultureInfo.InvariantCulture, out var d) ? d : null;

    private static DateTimeOffset? ParseCreatedAt(string? value)
        => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
}

/// <summary>
/// Maps the answer to an Efí card refund to the unified <see cref="Refund"/>. Efí only says it accepted the refund, so it
/// is on its way, and what was asked comes from the request.
/// </summary>
public sealed class EfiCobrancasRefundMapper : IMapper<EfiCardRefundResponse, Refund, RefundRequest>
{
    public RefundRequest? Context { get; set; }

    public Refund? Map(EfiCardRefundResponse? source)
        => source is null
            ? null
            : new Refund
            {
                Id = Context?.ChargeId ?? string.Empty,
                ChargeId = Context?.ChargeId ?? string.Empty,
                Amount = Context?.Amount,
                Status = PaymentStatus.Processing,
                ProviderStatus = source.Data,
            };

    public Refund? Map(EfiCardRefundResponse? source, Refund? destination) => Map(source);
}
