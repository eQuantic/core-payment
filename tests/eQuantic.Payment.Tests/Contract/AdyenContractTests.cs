using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>Adyen's Checkout API v71, as <c>https://docs.adyen.com</c> has it.</summary>
public class AdyenContractTests() : GatewayTest("adyen@v71")
{
    private const string Id = "8815658961765250";

    [Fact]
    public async Task A_charge_goes_with_the_customers_ip_address_and_the_return_address()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.CreditCard));

        Assert.Equal(TestCharge.Ip, sent.At("shopperIP"));
        Assert.Equal("https://shop.example.com/orders/9", sent.At("returnUrl"));
    }

    [Fact]
    public async Task A_charge_with_no_return_address_still_goes_with_one_since_Adyen_requires_it()
        => Assert.StartsWith("https://", (await Sent(TestCharge.Of(PaymentMethodType.Pix, returnUrl: null))).At("returnUrl"), StringComparison.Ordinal);

    [Theory]
    [InlineData("Avenida Paulista, 1000, Bela Vista", "Avenida Paulista", "1000")]
    [InlineData("Rua das Flores", "Rua das Flores", "S/N")]
    public async Task The_billing_address_has_street_and_number_apart(string line, string street, string number)
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer(line)));

        Assert.Equal(street, sent.At("billingAddress.street"));
        Assert.Equal(number, sent.At("billingAddress.houseNumberOrName"));
    }

    [Fact]
    public async Task A_refund_of_the_whole_charge_reverses_it_and_needs_no_amount()
    {
        Gateway.On("POST", $"/v71/payments/{Id}/reversals", Answer("adyen/reversal").With("paymentPspReference", Id));

        var refund = await Refunded(Id);

        Assert.Equal($$"""{"merchantAccount":"ADYEN_MERCHANT_ACCOUNT","reference":"{{Id}}"}""", Gateway.Last.Body);
        Assert.Equal((Id, PaymentStatus.Processing), (refund.ChargeId, refund.Status));
    }

    [Fact]
    public async Task A_capture_with_no_amount_is_refused_by_name_and_not_sent()
    {
        AssertRefused(await Provider.Charges.CaptureAsync(Id), MissingPaymentData.Code, "CaptureRequest.Amount");
        Assert.Empty(Gateway.Sent);
    }

    [Fact]
    public async Task A_capture_goes_with_its_amount()
    {
        Gateway.On("POST", $"/v71/payments/{Id}/captures", Answer("adyen/capture").With("paymentPspReference", Id));

        var response = await Provider.Charges.CaptureAsync(new CaptureRequest { ChargeId = Id, Amount = Money.Brl(30) });

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal(Id, response.Data!.Id);
        Assert.Equal("3000", Gateway.Last.At("amount.value"));
    }

    [Fact]
    public async Task A_refund_of_a_part_goes_with_its_amount()
    {
        Gateway.On("POST", $"/v71/payments/{Id}/refunds", Answer("adyen/refund").With("paymentPspReference", Id));

        await Refunded(Id, Money.Brl(5));

        Assert.Equal($$"""{"merchantAccount":"ADYEN_MERCHANT_ACCOUNT","amount":{"value":500,"currency":"BRL"},"reference":"{{Id}}"}""", Gateway.Last.Body);
    }

    [Fact]
    public async Task A_boleto_says_which_link_is_its_pdf()
    {
        Gateway.On("POST", "/v71/payments", Answer("adyen/payment-boleto"));

        var boleto = (await Provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Boleto))).Data!.Boleto!;

        Assert.StartsWith("https://", boleto.PdfUrl, StringComparison.Ordinal);
        Assert.Equal(boleto.PdfUrl, boleto.Url);
    }
}
