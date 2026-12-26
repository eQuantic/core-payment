using eQuantic.Mapper;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Pagarme.V4.Models;

namespace eQuantic.Payment.Pagarme.V4.Mapping;

/// <summary>Maps the unified <see cref="CreateChargeRequest"/> to a legacy Pagar.me v4 transaction request.</summary>
public sealed class V4TransactionRequestMapper : IMapper<CreateChargeRequest, V4TransactionRequest>
{
    /// <summary>The most characters in a boleto's instructions.</summary>
    private const int InstructionsLength = 255;

    /// <summary>The id of the transaction's only item when the charge has no reference, since Pagar.me requires one.</summary>
    private const string ItemId = "charge";

    public V4TransactionRequest? Map(CreateChargeRequest? source)
    {
        if (source is null)
        {
            return null;
        }

        var tx = new V4TransactionRequest
        {
            Amount = source.Amount.AmountInCents,
            PaymentMethod = PagarmeV4Wire.ToPaymentMethod(source.Method),
            ReferenceKey = source.ReferenceId,
            Customer = source.Customer is null ? null : MapCustomer(source.Customer),
            Items =
            [
                new V4Item
                {
                    Id = source.ReferenceId ?? ItemId,
                    Title = source.Description ?? "Charge",
                    UnitPrice = source.Amount.AmountInCents,
                    Quantity = 1,
                    Tangible = false,
                },
            ],
            Metadata = source.Metadata?.ToDictionary(kv => kv.Key, kv => kv.Value),
        };

        switch (source.Method)
        {
            case PaymentMethodType.CreditCard:
            case PaymentMethodType.DebitCard:
                tx.Installments = source.Card?.Installments ?? 1;
                tx.Capture = source.Capture;
                tx.Billing = MapBilling(source.Customer);
                if (source.Card?.Token is { } token)
                {
                    tx.CardId = token;
                }
                else if (source.Card is not null)
                {
                    tx.CardNumber = source.Card.Number;
                    tx.CardHolderName = source.Card.HolderName;
                    tx.CardExpirationDate = PagarmeV4Wire.ToExpirationDate(source.Card.ExpirationMonth, source.Card.ExpirationYear);
                    tx.CardCvv = source.Card.Cvv;
                }
                break;

            case PaymentMethodType.Pix:
                tx.PixExpirationDate = (source.AttemptedAt ?? DateTimeOffset.UtcNow).Add(source.Pix?.ExpiresIn ?? TimeSpan.FromHours(1));
                break;

            case PaymentMethodType.Boleto:
                tx.BoletoExpirationDate = source.Boleto?.DueDate;
                tx.BoletoInstructions = source.Boleto?.Instructions is { Length: > InstructionsLength } instructions
                    ? instructions[..InstructionsLength].TrimEnd()
                    : source.Boleto?.Instructions;
                break;
        }

        return tx;
    }

    public V4TransactionRequest? Map(CreateChargeRequest? source, V4TransactionRequest? destination) => Map(source);

    /// <summary>Who the card is billed to, which Pagar.me requires, with <see cref="V4TransactionRequest.Items"/>, to check for fraud.</summary>
    private static V4Billing? MapBilling(CustomerRequest? customer) => customer?.Address is not { } address
        ? null
        : new V4Billing
        {
            Name = customer.Name,
            Address = new V4Address
            {
                Street = address.Street,
                StreetNumber = address.NumberOrNone,
                Complementary = address.Line2,
                Neighborhood = address.Neighborhood,
                City = address.City,
                State = address.State.ToLowerInvariant(),
                Zipcode = new string(address.ZipCode.Where(char.IsAsciiDigit).ToArray()),
                Country = PagarmeV4Wire.ToCountry(address),
            },
        };

    private static V4Customer MapCustomer(CustomerRequest request) => new()
    {
        ExternalId = request.Email,
        Name = request.Name,
        Email = request.Email,
        Type = request.DocumentType == eQuantic.Payment.Models.Requests.DocumentType.Cnpj ? "corporation" : "individual",
        Documents = request.DocumentDigits is { } doc
            ?
            [
                new V4Document { Type = request.DocumentType == eQuantic.Payment.Models.Requests.DocumentType.Cnpj ? "cnpj" : "cpf", Number = doc },
            ]
            : null,
        Country = PagarmeV4Wire.ToCountry(request.Address),
        PhoneNumbers = PagarmeV4Wire.ToPhoneNumber(request.Phone) is { } phone ? [phone] : null,
    };
}
