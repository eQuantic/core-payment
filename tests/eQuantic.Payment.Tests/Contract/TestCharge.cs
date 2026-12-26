using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>
/// The one request a developer writes. It fills in what every gateway may need, and each takes its part. A test about
/// one part of it gives that part alone.
/// </summary>
internal static class TestCharge
{
    public const string Line = "Avenida Paulista, 1000, Bela Vista";
    public const string Ip = "203.0.113.7";

    /// <summary>When the attempt was made: what is relative to it can be checked to the second.</summary>
    public static readonly DateTimeOffset AttemptedAt = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    /// <summary>What a 3-D Secure server outside the gateway answers.</summary>
    public static readonly CardAuthentication Authentication = new()
    {
        Eci = "05",
        Cavv = "AAABB2gHA1B5EFNjWQcDAAAAAAB=",
        Xid = "Uk5ZanBHcWw2RjRCbEN5dGtiMTB=",
        Id = "a24a5d87-b1a1-4aef-a37b-2f30b91274e6",
        DirectoryServerTransactionId = "f38e6948-5388-41a6-bca4-b49723c19437",
        Version = "2.2.0",
    };

    public static CardDetails Token(CardAuthentication? authentication = null) => new()
    {
        Token = "tok_test",
        Brand = "visa",
        Authentication = authentication,
    };

    public static CardDetails Number(CardAuthentication? authentication = null) => new()
    {
        Number = "4111111111111111",
        HolderName = "GORBADOC OLDBUCK",
        ExpirationMonth = 12,
        ExpirationYear = 2030,
        Cvv = "123",
        Brand = "visa",
        Authentication = authentication,
    };

    public static CustomerRequest Customer(string line = Line, string? complement = "Sala 201", string? document = "94271564656", string? phone = "5511999998888", bool address = true) => new()
    {
        Name = "Gorbadoc Oldbuck",
        Email = "buyer@example.com",
        Document = document,
        Phone = phone,
        Address = address
            ? new AddressRequest { Line1 = line, Line2 = complement, City = "São Paulo", State = "SP", ZipCode = "01310-100" }
            : null,
    };

    public static CreateChargeRequest Of(
        PaymentMethodType method,
        CardDetails? card = null,
        CustomerRequest? customer = null,
        string? description = "Order 9",
        string? reference = "order-9",
        string? ip = Ip,
        string? returnUrl = "https://shop.example.com/orders/9",
        BoletoDetails? boleto = null,
        PixDetails? pix = null,
        bool capture = true) => new()
        {
            Amount = Money.Brl(150),
            Method = method,
            Customer = customer ?? Customer(),
            Card = method is PaymentMethodType.CreditCard or PaymentMethodType.DebitCard ? card ?? Token(Authentication) : null,
            Pix = pix,
            Boleto = boleto,
            CustomerIpAddress = ip,
            ReturnUrl = returnUrl,
            Description = description,
            ReferenceId = reference,
            IdempotencyKey = "attempt-9:create",
            AttemptedAt = AttemptedAt,
            Capture = capture,
        };

    /// <summary>
    /// The order Pagar.me v5 makes of <see cref="Of"/>. The page of its reference shows the order of another request, and
    /// an answer that is not to the charge asked is one its key was used for before.
    /// </summary>
    public static DocumentedAnswer PagarmeOrder(string answer) => DocumentedAnswer.Read($"pagarme-v5/{answer}")
        .With("amount", Of(PaymentMethodType.Pix).Amount.AmountInCents)
        .With("code", Of(PaymentMethodType.Pix).ReferenceId)
        .With("customer.email", Customer().Email);
}
