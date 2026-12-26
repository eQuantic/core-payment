using System.Net;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Efi;
using eQuantic.Payment.Efi.Cobrancas;
using eQuantic.Payment.Efi.Pix;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>Efí's Cobranças API, as <c>https://dev.efipay.com.br/docs/api-cobrancas</c> has it.</summary>
public class EfiCobrancasContractTests() : GatewayTest("efi@cobrancas")
{
    private const string Id = "511823";

    [Theory]
    [InlineData(null, "{}")]
    [InlineData(500L, """{"amount":500}""")]
    public async Task A_card_is_refunded_through_its_own_endpoint_and_is_processing(long? amount, string body)
    {
        Gateway.On("POST", $"/v1/charge/card/{Id}/refund", Answer("efi-cobrancas/charge-card-refunded"));

        var refund = await Refunded(Id, amount is { } cents ? Money.FromCents(cents) : null);

        Assert.Equal(body, Gateway.Last.Body);
        Assert.Equal((Id, PaymentStatus.Processing), (refund.ChargeId, refund.Status));
        Assert.Equal(amount, refund.Amount?.AmountInCents);
    }

    [Fact]
    public async Task A_cancel_Efi_took_is_a_canceled_charge_even_when_reading_it_back_fails()
    {
        Gateway
            .On("PUT", $"/v1/charge/{Id}/cancel", Answer("efi-cobrancas/charge-canceled"))
            .On("GET", $"/v1/charge/{Id}", Answer("efi-cobrancas/charge-canceled") with { Status = 500 });

        var response = await Provider.Charges.CancelAsync(Id);

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal((Id, PaymentStatus.Canceled), (response.Data!.Id, response.Data.Status));
    }

    [Fact]
    public async Task A_boleto_read_again_gives_its_line_its_link_and_its_due_date()
    {
        Gateway.On("GET", "/v1/charge/*", Answer("efi-cobrancas/charge-boleto-read"));

        var charge = await Read("1234567");

        Assert.Equal((PaymentMethodType.Boleto, PaymentStatus.Pending), (charge.Method, charge.Status));
        Assert.False(string.IsNullOrWhiteSpace(charge.Boleto!.DigitableLine));
        Assert.False(string.IsNullOrWhiteSpace(charge.Boleto.Url));
        Assert.False(string.IsNullOrWhiteSpace(charge.Boleto.PdfUrl));
        Assert.NotNull(charge.Boleto.DueDate);
    }

    [Fact]
    public async Task A_card_read_again_gives_its_last_digits_and_its_installments()
    {
        Gateway.On("GET", "/v1/charge/*", Answer("efi-cobrancas/charge-card-read"));

        var charge = await Read("391");

        Assert.Equal((PaymentMethodType.CreditCard, PaymentStatus.Failed), (charge.Method, charge.Status));
        Assert.Equal(("8502", 1), (charge.Card!.Last4, charge.Card.Installments));
    }

    [Fact]
    public async Task The_payers_address_goes_in_its_own_fields()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto, boleto: new BoletoDetails { Instructions = new string('a', 150) }));

        Assert.Equal("Avenida Paulista", sent.At("payment.banking_billet.customer.address.street"));
        Assert.Equal("1000", sent.At("payment.banking_billet.customer.address.number"));
        Assert.Equal("Bela Vista", sent.At("payment.banking_billet.customer.address.neighborhood"));

        // At most four lines of 100 characters.
        Assert.Equal([100, 50], sent.At("payment.banking_billet.message")!.Split('\n').Select(line => line.Length));
    }

    [Fact]
    public async Task A_debit_card_is_refused_and_not_charged_as_credit()
    {
        AssertRefused(await Provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.DebitCard)), "payment_method_type_unsupported", "DebitCard");
        await AssertMissing(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Number()), "CreateChargeRequest.Card.Token");
    }

    [Theory]
    [InlineData("5511999998888", "11999998888")]
    [InlineData("(11) 99999-8888", "11999998888")]
    [InlineData("5533334444", "5533334444")]
    public async Task The_phone_goes_without_the_countrys_code(string phone, string expected)
        => Assert.Equal(expected, (await Sent(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer(phone: phone)))).At("payment.banking_billet.customer.phone_number"));

    [Fact]
    public async Task A_charge_read_again_has_the_reference_it_was_created_with()
    {
        Gateway.On("GET", "/v1/charge/*", Answer("efi-cobrancas/charge-card-read").With("data.custom_id", "order-9").With("data.payment.credit_card.installments", 3));

        var charge = await Read("391");

        Assert.Equal(("order-9", 3), (charge.ReferenceId, charge.Card!.Installments));
    }
}

/// <summary>Efí's Pix API, as <c>https://dev.efipay.com.br/docs/api-pix</c> has it.</summary>
public class EfiPixContractTests() : GatewayTest("efi@pix")
{
    [Fact]
    public async Task What_is_not_a_Pix_is_refused_as_on_every_gateway()
    {
        AssertRefused(await Provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Boleto)), "payment_method_type_unsupported", "only supports PIX");
        Assert.Empty(Gateway.Sent);
    }
}

/// <summary>Both of Efí's APIs ask for a token first, and may refuse the credentials there.</summary>
public class EfiCredentialsTests
{
    public static TheoryData<string> BothApis => new("pix", "cobrancas");

    // https://dev.efipay.com.br/docs/api-pix/credenciais
    private const string Refusal = """{ "error": "invalid_client", "error_description": "Invalid or inactive credentials" }""";

    [Theory]
    [MemberData(nameof(BothApis))]
    public async Task Refused_credentials_are_an_answer_and_not_an_exception(string api)
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Unauthorized, Refusal);

        var response = await Provider(api, new HttpClient(handler) { BaseAddress = new Uri(EfiDefaults.PixBaseUrl) }).Charges.GetAsync("1");

        Assert.False(response.Success);
        Assert.Equal(401, response.Error!.HttpStatusCode);
        Assert.Contains("Invalid or inactive credentials", response.Error.Message, StringComparison.Ordinal);
        Assert.Equal(Refusal, response.RawResponse);
        Assert.Single(handler.Requests);
    }

    [Theory]
    [MemberData(nameof(BothApis))]
    public async Task A_network_failure_still_throws(string api)
    {
        using var http = new HttpClient(new Unreachable()) { BaseAddress = new Uri(EfiDefaults.PixBaseUrl) };

        await Assert.ThrowsAsync<HttpRequestException>(() => Provider(api, http).Charges.GetAsync("1"));
    }

    private static IPaymentProvider Provider(string api, HttpClient http) => api == "pix"
        ? new EfiPixProvider(new EfiPixClient(http, new EfiTokenProvider(http, "id", "secret", EfiDefaults.PixTokenPath)), TestMapperFactory.Create(), "key")
        : new EfiCobrancasProvider(new EfiCobrancasClient(http, new EfiTokenProvider(http, "id", "secret", EfiDefaults.CobrancasTokenPath)), TestMapperFactory.Create());

    private sealed class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("No route to host");
    }
}
