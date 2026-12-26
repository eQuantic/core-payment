using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>Asaas's API v3, as <c>https://docs.asaas.com/reference</c> has it.</summary>
public class AsaasContractTests() : GatewayTest("asaas@v3")
{
    private const string Id = "pay_080225913252";

    [Fact]
    public async Task A_card_goes_with_the_customers_ip_address_and_the_holders_street_number()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Number()));

        Assert.Equal(TestCharge.Ip, sent.At("remoteIp"));
        Assert.Equal("1000", sent.At("creditCardHolderInfo.addressNumber"));
        Assert.Equal("01310-100", sent.At("creditCardHolderInfo.postalCode"));
    }

    [Fact]
    public async Task The_payer_goes_with_number_and_neighborhood_in_their_own_fields()
    {
        await Sent(TestCharge.Of(PaymentMethodType.Boleto));

        var customer = Gateway.Sent.Single(sent => sent.Path == "/v3/customers");
        Assert.Equal("Avenida Paulista", customer.At("address"));
        Assert.Equal("1000", customer.At("addressNumber"));
        Assert.Equal("Bela Vista", customer.At("province"));
        Assert.Equal("Sala 201", customer.At("complement"));
    }

    [Fact]
    public async Task What_Asaas_requires_to_charge_a_cards_number_is_asked_for_by_name()
    {
        await AssertMissing(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Number(), ip: null), "CreateChargeRequest.CustomerIpAddress");
        await AssertMissing(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Number(), TestCharge.Customer(phone: null)), "CreateChargeRequest.Customer.Phone");
        await AssertMissing(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Number(), TestCharge.Customer(document: null)), "CreateChargeRequest.Customer.Document");
        await AssertMissing(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Number(), TestCharge.Customer(address: false)), "CreateChargeRequest.Customer.Address");
    }

    [Fact]
    public async Task A_stored_card_with_no_ip_address_is_for_Asaas_to_judge()
        => Assert.Null((await Sent(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Token(), ip: null))).At("remoteIp"));

    [Fact]
    public async Task A_debit_card_is_refused_and_not_charged_as_credit()
    {
        AssertRefused(await Provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.DebitCard)), "payment_method_type_unsupported", "DebitCard");
        Assert.Empty(Gateway.Sent);
    }

    [Theory]
    [InlineData("DONE", PaymentStatus.Refunded)]
    [InlineData("PENDING", PaymentStatus.Processing)]
    [InlineData("AWAITING_CRITICAL_ACTION_AUTHORIZATION", PaymentStatus.Processing)]
    [InlineData("AWAITING_CUSTOMER_EXTERNAL_AUTHORIZATION", PaymentStatus.Processing)]
    [InlineData("CANCELLED", PaymentStatus.Canceled)]
    public async Task A_refund_in_part_of_a_received_payment_says_what_became_of_the_refund(string status, PaymentStatus expected)
    {
        Gateway.On("POST", $"/v3/payments/{Id}/refund", Answer("asaas/payment-refunded").With("status", "RECEIVED").With("refunds[0].status", status));

        var refund = await Refunded(Id, Money.Brl(40));

        Assert.Equal("""{"value":40}""", Gateway.Last.Body);
        Assert.Equal(expected, refund.Status);
        Assert.Equal(status, refund.ProviderStatus);
        Assert.Equal(Money.Brl(40), refund.Amount);
    }

    [Fact]
    public async Task The_refund_answered_is_the_latest_one()
    {
        var earlier = System.Text.Json.Nodes.JsonNode.Parse("""{ "dateCreated": "2024-10-01 10:19:06", "status": "DONE", "value": 10 }""");
        var latest = System.Text.Json.Nodes.JsonNode.Parse("""{ "dateCreated": "2024-10-18 10:19:06", "status": "PENDING", "value": 40 }""");
        Gateway.On("POST", $"/v3/payments/{Id}/refund", Answer("asaas/payment-refunded").With("refunds", new System.Text.Json.Nodes.JsonArray(latest, earlier)));

        var refund = await Refunded(Id, Money.Brl(40));

        Assert.Equal((PaymentStatus.Processing, Money.Brl(40)), (refund.Status, refund.Amount));
    }

    [Theory]
    [InlineData("REFUND_IN_PROGRESS", PaymentStatus.Processing)]
    [InlineData("AWAITING_CHARGEBACK_REVERSAL", PaymentStatus.Chargeback)]
    [InlineData("AUTHORIZED", PaymentStatus.Authorized)]
    [InlineData("DUNNING_REQUESTED", PaymentStatus.Pending)]
    [InlineData("DUNNING_RECEIVED", PaymentStatus.Paid)]
    public async Task Every_status_a_payment_has_is_known(string status, PaymentStatus expected)
    {
        Gateway.On("GET", $"/v3/payments/{Id}", Answer("asaas/payment").With("billingType", "CREDIT_CARD").With("refunds", null).With("status", status));

        Assert.Equal(expected, (await Read(Id)).Status);
    }

    [Fact]
    public async Task A_capture_takes_the_whole_amount_or_nothing()
    {
        var authorized = Answer("asaas/payment").With("billingType", "CREDIT_CARD").With("refunds", null).With("status", "AUTHORIZED").With("value", 50);
        Gateway
            .On("GET", $"/v3/payments/{Id}", authorized)
            .On("POST", $"/v3/payments/{Id}/captureAuthorizedPayment", authorized.With("status", "CONFIRMED"));

        AssertRefused(await Provider.Charges.CaptureAsync(Id, Money.Brl(30)), PartialCapture.UnsupportedCode, Money.Brl(50).ToString());
        Assert.DoesNotContain(Gateway.Sent, sent => sent.Method == "POST");

        var whole = await Provider.Charges.CaptureAsync(Id, Money.Brl(50));

        Assert.True(whole.Success, whole.Error?.Message);
        Assert.Equal(PaymentStatus.Paid, whole.Data!.Status);
    }

    [Theory]
    [InlineData("REFUNDED", PaymentStatus.Refunded)]
    [InlineData("REFUND_REQUESTED", PaymentStatus.Processing)]
    public async Task A_refund_with_no_entry_of_its_own_is_read_from_the_payment(string status, PaymentStatus expected)
    {
        Gateway.On("POST", $"/v3/payments/{Id}/refund", Answer("asaas/payment-refunded").With("refunds", null).With("status", status));

        Assert.Equal(expected, (await Refunded(Id)).Status);
    }

    [Fact]
    public async Task A_customer_Asaas_already_has_goes_by_its_id_and_none_is_created()
    {
        Gateway.On("POST", "/v3/payments", Answer("asaas/payment")).On("GET", "/v3/payments/*/identificationField", Answer("asaas/boleto-line"));

        var response = await Provider.Charges.CreateAsync(new CreateChargeRequest { Amount = Money.Brl(150), Method = PaymentMethodType.Boleto, CustomerId = "cus_G7Dvo4iphUNk" });

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal("cus_G7Dvo4iphUNk", Gateway.Sent[0].At("customer"));
        Assert.DoesNotContain(Gateway.Sent, sent => sent.Path == "/v3/customers");
    }
}
