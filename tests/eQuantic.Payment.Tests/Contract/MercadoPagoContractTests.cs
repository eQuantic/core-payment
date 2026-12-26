using System.Text.Json.Nodes;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>Mercado Pago's Payments API, as <c>https://www.mercadopago.com.br/developers/pt/reference</c> has it.</summary>
public class MercadoPagoPaymentsContractTests() : GatewayTest("mercadopago@payments")
{
    private const string Id = "20359978";

    [Fact]
    public async Task A_boleto_expires_at_the_end_of_its_day_in_Brazil()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto, boleto: new BoletoDetails { DueDate = new DateOnly(2027, 1, 15) }));

        Assert.Equal("2027-01-15T23:59:59-03:00", sent.At("date_of_expiration"));
    }

    [Fact]
    public async Task The_address_goes_in_its_own_fields()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto));

        Assert.Equal("Avenida Paulista", sent.At("payer.address.street_name"));
        Assert.Equal("1000", sent.At("payer.address.street_number"));
        Assert.Equal("Bela Vista", sent.At("payer.address.neighborhood"));
        Assert.Equal("SP", sent.At("payer.address.federal_unit"));
    }

    [Fact]
    public async Task The_customers_ip_address_is_there_for_the_antifraud()
        => Assert.Equal(TestCharge.Ip, (await Sent(TestCharge.Of(PaymentMethodType.CreditCard))).At("additional_info.ip_address"));

    [Theory]
    [InlineData("approved", PaymentStatus.Refunded)]
    [InlineData("in_process", PaymentStatus.Processing)]
    [InlineData("authorized", PaymentStatus.Processing)]
    [InlineData("rejected", PaymentStatus.Failed)]
    [InlineData("cancelled", PaymentStatus.Canceled)]
    public async Task A_refund_says_what_became_of_the_refund(string status, PaymentStatus expected)
    {
        Gateway.On("POST", $"/v1/payments/{Id}/refunds", Answer("mercadopago-payments/refund").With("status", status));

        var refund = await Refunded(Id, Money.Brl(5));

        Assert.Equal(expected, refund.Status);
        Assert.Equal(status, refund.ProviderStatus);
    }

    [Fact]
    public async Task Metadata_that_is_not_text_does_not_lose_the_charge()
    {
        Gateway.On("GET", $"/v1/payments/{Id}", Answer("mercadopago-payments/payment-read").With("metadata", new JsonObject { ["order"] = 9, ["buyer"] = new JsonObject { ["vip"] = true } }));

        var charge = await Read(Id);

        Assert.Equal("9", charge.Metadata!["order"]);
        Assert.Equal("""{"vip":true}""", charge.Metadata["buyer"]);
    }

    [Fact]
    public async Task A_card_goes_by_its_token_and_its_brand()
    {
        await AssertMissing(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Number()), "CreateChargeRequest.Card.Token");
        await AssertMissing(TestCharge.Of(PaymentMethodType.CreditCard, new CardDetails { Token = "tok_test" }), "CreateChargeRequest.Card.Brand");
    }
}

/// <summary>Mercado Pago's Orders API, as <c>https://www.mercadopago.com.br/developers/pt/reference</c> has it.</summary>
public class MercadoPagoOrdersContractTests() : GatewayTest("mercadopago@orders")
{
    private const string Id = "ORDTST01KB00C5QRFKWERZQW5D6THPYQ";

    [Fact]
    public async Task A_Pix_goes_with_nothing_the_reference_does_not_have()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Pix, pix: new PixDetails { ExpiresIn = TimeSpan.FromMinutes(45) }));

        Assert.Equal(
            ["type", "total_amount", "external_reference", "processing_mode", "capture_mode", "description", "transactions", "payer"],
            JsonNode.Parse(sent.Body!)!.AsObject().Select(field => field.Key));
        Assert.Equal("""{"amount":"150.00","payment_method":{"id":"pix","type":"bank_transfer"},"expiration_time":"PT45M"}""", sent.At("transactions.payments[0]"));
    }

    [Fact]
    public async Task An_order_has_the_reference_Mercado_Pago_requires_even_when_the_charge_has_none()
        => Assert.False(string.IsNullOrWhiteSpace((await Sent(TestCharge.Of(PaymentMethodType.Pix, reference: null))).At("external_reference")));

    [Fact]
    public async Task A_boleto_is_named_as_documented_and_goes_with_the_whole_address()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto, boleto: new BoletoDetails { DueDate = new DateOnly(2026, 12, 29) }));

        Assert.Equal("""{"id":"boleto","type":"ticket"}""", sent.At("transactions.payments[0].payment_method"));
        Assert.Equal("Avenida Paulista", sent.At("payer.address.street_name"));
        Assert.Equal("1000", sent.At("payer.address.street_number"));
        Assert.Equal("Bela Vista", sent.At("payer.address.neighborhood"));
        Assert.Equal("SP", sent.At("payer.address.state"));

        // The attempt was made on the 26th.
        Assert.Equal("P3D", sent.At("transactions.payments[0].expiration_time"));
    }

    [Fact]
    public async Task A_boleto_with_no_neighborhood_is_refused_by_name()
    {
        await AssertMissing(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer("Rua das Flores, 12")), "neighborhood");
        await AssertMissing(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer(address: false)), "CreateChargeRequest.Customer.Address");
        await AssertMissing(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer(document: null)), "CreateChargeRequest.Customer.Document");
    }

    [Fact]
    public async Task A_card_awaiting_its_capture_reads_authorized()
    {
        Gateway.On("GET", $"/v1/orders/{Id}", Answer("mercadopago-orders/order-card").With("id", Id).With("status", "action_required").With("status_detail", "waiting_capture"));

        Assert.Equal(PaymentStatus.Authorized, (await Read(Id)).Status);
    }

    [Fact]
    public async Task A_refund_of_a_part_names_the_payment_and_answers_its_amount()
    {
        Gateway
            .On("GET", $"/v1/orders/{Id}", Answer("mercadopago-orders/order-pix"))
            .On("POST", $"/v1/orders/{Id}/refund", Answer("mercadopago-orders/order-refunded").With("id", Id).With("transactions.refunds[0].amount", "5.00"));

        var refund = await Refunded(Id, Money.Brl(5));

        Assert.Equal("""{"transactions":[{"id":"PAY01KB00C5QRFKWERZQW5DX6XMMJ","amount":"5.00"}]}""", Gateway.Last.Body);
        Assert.Equal(PaymentStatus.Refunded, refund.Status);
        Assert.Equal(Money.Brl(5), refund.Amount);
    }

    [Fact]
    public async Task A_refund_of_the_whole_order_has_no_body()
    {
        Gateway.On("POST", $"/v1/orders/{Id}/refund", Answer("mercadopago-orders/order-refunded").With("id", Id));

        await Refunded(Id);

        Assert.True(string.IsNullOrEmpty(Gateway.Last.Body));
    }

    [Fact]
    public async Task A_capture_takes_the_whole_amount_or_nothing()
    {
        Gateway
            .On("GET", $"/v1/orders/{Id}", Answer("mercadopago-orders/order-card").With("id", Id).With("total_amount", "50.00"))
            .On("POST", $"/v1/orders/{Id}/capture", Answer("mercadopago-orders/order-card").With("id", Id));

        AssertRefused(await Provider.Charges.CaptureAsync(Id, Money.Brl(30)), PartialCapture.UnsupportedCode, Money.Brl(50).ToString());
        Assert.DoesNotContain(Gateway.Sent, sent => sent.Method == "POST");

        var whole = await Provider.Charges.CaptureAsync(Id, Money.Brl(50));

        Assert.True(whole.Success, whole.Error?.Message);
        Assert.Equal(PaymentStatus.Paid, whole.Data!.Status);
    }

    [Theory]
    [InlineData("processed", PaymentStatus.Refunded)]
    [InlineData("processing", PaymentStatus.Processing)]
    [InlineData("failed", PaymentStatus.Failed)]
    [InlineData("canceled", PaymentStatus.Canceled)]
    public async Task The_refund_answered_is_the_latest_one_and_says_what_became_of_it(string status, PaymentStatus expected)
    {
        var refunded = Answer("mercadopago-orders/order-refunded").With("id", Id);
        var earlier = JsonNode.Parse("""{ "id": "REF01", "transaction_id": "PAY01", "amount": "1.00", "status": "processed" }""");
        var latest = JsonNode.Parse($$"""{ "id": "REF02", "transaction_id": "PAY01", "amount": "5.00", "status": "{{status}}" }""");
        Gateway.On("POST", $"/v1/orders/{Id}/refund", refunded.With("transactions.refunds", new JsonArray(earlier, latest)));

        var refund = await Refunded(Id);

        Assert.Equal(("REF02", Money.Brl(5), expected), (refund.Id, refund.Amount, refund.Status));
    }

    [Fact]
    public async Task The_charges_reference_is_the_orders()
        => Assert.Equal("order-9", (await Sent(TestCharge.Of(PaymentMethodType.Pix))).At("external_reference"));

    [Fact]
    public async Task An_order_needs_who_pays_it()
        => await AssertMissing(new CreateChargeRequest { Amount = Money.Brl(150), Method = PaymentMethodType.Pix }, "CreateChargeRequest.Customer");
}
