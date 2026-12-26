using eQuantic.Payment.Cielo;
using eQuantic.Payment.Cielo.V3;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>Cielo's e-commerce API 3.0, as <c>https://docs.cielo.com.br/ecommerce-cielo/reference</c> has it.</summary>
public class CieloContractTests() : GatewayTest("cielo@3.0")
{
    private const string Id = "660589f1-1076-4c8e-80fd-b001942f8915";
    private const string SandboxBaseUrl = "https://apisandbox.cieloecommerce.cielo.com.br/";

    [Fact]
    public async Task A_Pix_goes_with_its_provider_and_expiry_and_says_when_it_expires()
    {
        Gateway.On("POST", "/1/sales/", Answer("cielo/sale-pix").With("Payment.PaymentId", Id).With("Payment.QrCode.Expiration", 1800));

        var before = DateTimeOffset.UtcNow;
        var charge = (await Provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix, pix: new PixDetails { ExpiresIn = TimeSpan.FromMinutes(30) }))).Data!;

        Assert.Equal("Cielo2", Gateway.Last.At("Payment.Provider"));
        Assert.Equal("1800", Gateway.Last.At("Payment.QrCode.Expiration"));
        Assert.InRange(charge.Pix!.ExpiresAt!.Value, before.AddMinutes(30), DateTimeOffset.UtcNow.AddMinutes(30));
    }

    [Fact]
    public async Task In_the_sandbox_a_Pix_goes_to_the_simulator_and_a_boleto_to_the_registered_bank()
    {
        var provider = new CieloV3Provider(
            new CieloClient(Gateway.Client(SandboxBaseUrl), CieloDefaults.QueryBaseUrl),
            TestMapperFactory.Create(),
            new CieloOptions { MerchantId = "id", MerchantKey = "key", BaseUrl = SandboxBaseUrl, BoletoProvider = "BancoDoBrasil3" });
        Gateway.On("POST", "/1/sales/", Answer("cielo/sale-pix"), Answer("cielo/sale-boleto"));

        await provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));
        await provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Boleto));

        Assert.Equal(["Simulado", "BancoDoBrasil3"], Gateway.Sent.Select(sent => sent.At("Payment.Provider")));
    }

    [Fact]
    public async Task A_scheduled_Pix_refund_is_processing()
    {
        Gateway.On("PUT", $"/1/sales/{Id}/void", Answer("cielo/sale-pix-refund-scheduled"));

        var refund = await Refunded(Id, Money.Brl(5));

        Assert.Equal(PaymentStatus.Processing, refund.Status);
        Assert.Equal("2", refund.ProviderStatus);
        Assert.Equal(Money.Brl(5), refund.Amount);
    }

    [Theory]
    [InlineData(10, PaymentStatus.Refunded)]
    [InlineData(11, PaymentStatus.Refunded)]
    [InlineData(3, PaymentStatus.Failed)]
    [InlineData(13, PaymentStatus.Failed)]
    public async Task A_voided_and_a_refunded_sale_both_give_the_money_back(int status, PaymentStatus expected)
    {
        Gateway.On("PUT", $"/1/sales/{Id}/void", Answer("cielo/sale-voided").With("Status", status));

        var refund = await Refunded(Id);

        Assert.Equal(expected, refund.Status);
        Assert.Equal(status.ToString(), refund.ProviderStatus);
    }

    [Theory]
    [InlineData(PaymentMethodType.CreditCard, "CreditCard")]
    [InlineData(PaymentMethodType.DebitCard, "DebitCard")]
    public async Task A_card_goes_with_its_authentication_and_the_brand_as_documented(PaymentMethodType method, string field)
    {
        var sent = await Sent(TestCharge.Of(method, TestCharge.Number(TestCharge.Authentication)));

        Assert.Equal("Visa", sent.At($"Payment.{field}.Brand"));
        Assert.Equal("true", sent.At("Payment.Authenticate"));
        Assert.Equal(
            """{"Eci":5,"Cavv":"AAABB2gHA1B5EFNjWQcDAAAAAAB=","Xid":"Uk5ZanBHcWw2RjRCbEN5dGtiMTB=","ReferenceID":"a24a5d87-b1a1-4aef-a37b-2f30b91274e6","Version":"2.2.0"}""",
            Compact(sent.At("Payment.ExternalAuthentication")!));
    }

    [Theory]
    [InlineData("mastercard", "Master")]
    [InlineData("master", "Master")]
    [InlineData("VISA", "Visa")]
    [InlineData("elo", "Elo")]
    [InlineData("amex", "Amex")]
    [InlineData("hipercard", "Hipercard")]
    [InlineData("aura", "Aura")]
    [InlineData("jcb", "JCB")]
    [InlineData("diners", "Diners")]
    [InlineData("discover", "Discover")]
    public async Task The_brand_is_the_one_Cielo_lists(string brand, string expected)
        => Assert.Equal(expected, (await Sent(TestCharge.Of(PaymentMethodType.CreditCard, new CardDetails { Token = "tok_test", Brand = brand }))).At("Payment.CreditCard.Brand"));

    [Fact]
    public async Task A_boleto_goes_with_its_bank_and_the_payers_whole_address()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto, boleto: new BoletoDetails { DueDate = new DateOnly(2027, 1, 15) }));

        Assert.Equal("BancoDoBrasil3", sent.At("Payment.Provider"));
        Assert.Equal("2027-01-15", sent.At("Payment.ExpirationDate"));
        Assert.Equal("Avenida Paulista", sent.At("Customer.Address.Street"));
        Assert.Equal("1000", sent.At("Customer.Address.Number"));
        Assert.Equal("Bela Vista", sent.At("Customer.Address.District"));
        Assert.Equal("Sala 201", sent.At("Customer.Address.Complement"));
        Assert.Equal("São Paulo", sent.At("Customer.Address.City"));
        Assert.Equal("SP", sent.At("Customer.Address.State"));
        Assert.Equal("01310-100", sent.At("Customer.Address.ZipCode"));
        Assert.Equal("BRA", sent.At("Customer.Address.Country"));
    }

    [Theory]
    [InlineData(1, PaymentStatus.Pending)]
    [InlineData(2, PaymentStatus.Paid)]
    [InlineData(0, PaymentStatus.Failed)]
    public async Task A_boletos_status_is_a_boletos_and_not_a_cards(int status, PaymentStatus expected)
    {
        Gateway.On("GET", "/1/sales/*", Answer("cielo/sale-boleto").With("Payment.Status", status));

        Assert.Equal(expected, (await Read(Id)).Status);
    }

    [Fact]
    public async Task What_Cielo_requires_is_asked_for_by_name()
    {
        await AssertMissing(TestCharge.Of(PaymentMethodType.DebitCard, TestCharge.Token()), "CardDetails.Authentication");
        await AssertMissing(TestCharge.Of(PaymentMethodType.CreditCard, new CardDetails { Token = "tok_test" }), "CreateChargeRequest.Card.Brand");
        await AssertMissing(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer(address: false)), "CreateChargeRequest.Customer.Address");
        await AssertMissing(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer("Rua das Flores, 12")), "neighborhood");

        var noBank = new CieloV3Provider(
            new CieloClient(Gateway.Client(CieloDefaults.BaseUrl), CieloDefaults.QueryBaseUrl),
            TestMapperFactory.Create(),
            new CieloOptions { MerchantId = "id", MerchantKey = "key" });

        AssertRefused(await noBank.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Boleto)), "payment_data_missing", "CieloOptions.BoletoProvider");
        Assert.Empty(Gateway.Sent);
    }

    private static string Compact(string json) => json.Replace(" ", "").Replace("\n", "");

    [Fact]
    public async Task A_stored_card_goes_by_its_token()
        => Assert.Equal("tok_test", (await Sent(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Token()))).At("Payment.CreditCard.CardToken"));

    [Fact]
    public async Task A_capture_and_a_cancel_say_what_became_of_the_sale()
    {
        Gateway
            .On("PUT", $"/1/sales/{Id}/capture", Answer("cielo/sale-captured"))
            .On("PUT", $"/1/sales/{Id}/void", Answer("cielo/sale-pix-refund-scheduled"));

        var captured = await Provider.Charges.CaptureAsync(Id, Money.Brl(30));
        var canceled = await Provider.Charges.CancelAsync(Id);

        Assert.Equal((PaymentStatus.Paid, Money.Brl(30)), (captured.Data!.Status, captured.Data.Amount));

        // Status 2 is a paid sale on a capture. On a void, it is one whose money is on its way back.
        Assert.Equal(PaymentStatus.Processing, canceled.Data!.Status);
    }

    [Fact]
    public async Task A_code_answered_as_a_number_does_not_lose_the_refund()
    {
        // The page's example has "ReturnCode": "0", and its table types the codes as numbers.
        Gateway.On("PUT", $"/1/sales/{Id}/void", Answer("cielo/sale-pix-refund-scheduled").With("ReturnCode", 0).With("ReasonMessage", 8));

        Assert.Equal(PaymentStatus.Processing, (await Refunded(Id)).Status);
    }
}
