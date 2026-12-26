using eQuantic.Mapper;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Pagarme.V5.Models;

namespace eQuantic.Payment.Pagarme.V5.Mapping;

/// <summary>Maps the unified <see cref="CreateChargeRequest"/> to a Pagar.me v5 order request.</summary>
public sealed class V5OrderRequestMapper(IMapperFactory mapperFactory) : IMapper<CreateChargeRequest, V5OrderRequest>
{
    /// <summary>The most characters Pagar.me takes in a card's statement descriptor; it refuses the charge over them.</summary>
    private const int StatementDescriptorLength = 13;

    /// <summary>The most characters in a boleto's instructions.</summary>
    private const int InstructionsLength = 256;

    /// <summary>
    /// The last second of the due date as Pagar.me writes it (<c>2023-07-24T23:59:59Z</c>), which is that same day in
    /// Brazil too. Its first second is still the evening before there.
    /// </summary>
    private static readonly TimeOnly EndOfDay = new(23, 59, 59);

    /// <summary>The code of the order's only item when the charge has no reference, since Pagar.me requires one.</summary>
    private const string ItemCode = "charge";

    public V5OrderRequest? Map(CreateChargeRequest? source)
    {
        if (source is null)
        {
            return null;
        }

        var payment = new V5PaymentRequest { PaymentMethod = PagarmeV5Wire.ToPaymentMethod(source.Method) };

        switch (source.Method)
        {
            case PaymentMethodType.CreditCard:
                payment.CreditCard = new V5CreditCardPaymentRequest
                {
                    OperationType = source.Capture ? "auth_and_capture" : "auth_only",
                    Installments = source.Card?.Installments ?? 1,
                    StatementDescriptor = Shorten(source.Description, StatementDescriptorLength),
                    CardToken = source.Card?.Token,
                    Card = MapCard(source.Card),
                    Authentication = MapAuthentication(source.Card?.Authentication),
                };
                break;

            case PaymentMethodType.DebitCard:
                payment.DebitCard = new V5DebitCardPaymentRequest
                {
                    StatementDescriptor = Shorten(source.Description, StatementDescriptorLength),
                    CardToken = source.Card?.Token,
                    Card = MapCard(source.Card),
                    Authentication = MapAuthentication(source.Card?.Authentication),
                };
                break;

            case PaymentMethodType.Pix:
                payment.Pix = new V5PixPaymentRequest
                {
                    ExpiresIn = (int)(source.Pix?.ExpiresIn ?? TimeSpan.FromHours(1)).TotalSeconds,
                };
                break;

            case PaymentMethodType.Boleto:
                payment.Boleto = new V5BoletoPaymentRequest
                {
                    DueAt = source.Boleto?.DueDate is { } due ? new DateTimeOffset(due.ToDateTime(EndOfDay), TimeSpan.Zero) : null,
                    Instructions = Shorten(source.Boleto?.Instructions, InstructionsLength),
                };
                break;
        }

        return new V5OrderRequest
        {
            Code = source.ReferenceId,
            Closed = true,
            Items =
            [
                new V5OrderItemRequest
                {
                    Amount = source.Amount.AmountInCents,
                    Description = source.Description ?? "Charge",
                    Quantity = 1,
                    Code = source.ReferenceId ?? ItemCode,
                },
            ],
            // One or the other: Pagar.me takes the id of a customer it has, or the data of one.
            CustomerId = source.CustomerId,
            Customer = source.Customer is null || source.CustomerId is not null
                ? null
                : mapperFactory.GetMapper<CustomerRequest, V5CustomerRequest>().Map(source.Customer),
            Payments = [payment],
            Metadata = source.Metadata?.ToDictionary(kv => kv.Key, kv => kv.Value),
        };
    }

    public V5OrderRequest? Map(CreateChargeRequest? source, V5OrderRequest? destination) => Map(source);

    private static string? Shorten(string? text, int length) => text?.Length > length ? text[..length].TrimEnd() : text;

    /// <summary>
    /// The card's authentication: by its id when Pagar.me's own 3DS made it, by its result when another did, which is
    /// what a cryptogram or an indicator says.
    /// </summary>
    private static V5CardAuthenticationRequest? MapAuthentication(CardAuthentication? authentication)
    {
        if (authentication is not { HasResult: true })
        {
            return null;
        }

        return new V5CardAuthenticationRequest
        {
            ThreedSecure = authentication.Cavv is null && authentication.Eci is null
                ? new V5ThreeDSecureRequest { Mpi = "pagarme", TransactionId = authentication.Id }
                : new V5ThreeDSecureRequest
                {
                    Mpi = "third_party",
                    Eci = authentication.Eci,
                    Cavv = authentication.Cavv,
                    TransactionId = authentication.Id ?? authentication.Xid,
                    DsTransactionId = authentication.DirectoryServerTransactionId,
                    Version = authentication.Version,
                },
        };
    }

    private static V5CardRequest? MapCard(CardDetails? card)
        => card is null || card.Token is not null
            ? null
            : new V5CardRequest
            {
                Number = card.Number,
                HolderName = card.HolderName,
                ExpMonth = card.ExpirationMonth,
                ExpYear = card.ExpirationYear,
                Cvv = card.Cvv,
            };
}
