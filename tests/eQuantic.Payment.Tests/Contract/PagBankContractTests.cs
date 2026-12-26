using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>PagBank's Orders API, as <c>https://developer.pagbank.com.br/reference</c> has it.</summary>
public class PagBankContractTests() : GatewayTest("pagseguro@orders")
{
    private const string Id = "ORDE_3D560F48-E086-4F3C-A5A1-B7AB7BEACC2C";
    private const string Payment = "CHAR_3DED16B7-BD4C-4187-945D-26D165719B86";

    [Fact]
    public async Task A_Pix_is_read_unpaid_read_paid_and_refunded_by_the_id_its_creation_returned()
    {
        Gateway
            .On("POST", "/orders", Answer("pagbank/order-pix-waiting"))
            .On("GET", $"/orders/{Id}", Answer("pagbank/order-pix-waiting"), Answer("pagbank/order-pix-paid").With("id", Id))
            .On("POST", $"/charges/{Payment}/cancel", Answer("pagbank/charge-refunded-whole").With("id", Payment));

        var created = (await Provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix))).Data!;
        var unpaid = await Read(created.Id);
        var paid = await Read(created.Id);
        var refund = await Refunded(created.Id);

        Assert.Equal(Id, created.Id);
        Assert.Equal((Id, PaymentMethodType.Pix, PaymentStatus.Pending), (unpaid.Id, unpaid.Method, unpaid.Status));
        Assert.Equal(created.Pix!.QrCode, unpaid.Pix!.QrCode);
        Assert.Equal((Id, PaymentMethodType.Pix, PaymentStatus.Paid), (paid.Id, paid.Method, paid.Status));
        Assert.Equal((Id, PaymentStatus.Refunded), (refund.ChargeId, refund.Status));
    }

    [Fact]
    public async Task An_order_that_answers_its_code_in_the_deprecated_field_is_still_read()
    {
        Gateway.On("GET", "/orders/*", Answer("pagbank/order-pix-qr-code"));

        var charge = await Read(Id);

        Assert.Equal(PaymentMethodType.Pix, charge.Method);
        Assert.Equal(PaymentStatus.Pending, charge.Status);
        Assert.False(string.IsNullOrWhiteSpace(charge.Pix?.QrCode));
    }

    [Fact]
    public async Task A_refund_of_a_Pix_nobody_paid_is_refused_and_not_sent()
    {
        Gateway.On("GET", $"/orders/{Id}", Answer("pagbank/order-pix-waiting"));

        var response = await Provider.Refunds.CreateAsync(new RefundRequest { ChargeId = Id });

        Assert.False(response.Success);
        Assert.Contains("no payment to refund", response.Error!.Message, StringComparison.Ordinal);
        Assert.All(Gateway.Sent, sent => Assert.Equal("GET", sent.Method));
    }

    [Fact]
    public async Task A_boletos_instructions_go_over_its_two_lines()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto, boleto: new BoletoDetails
        {
            DueDate = new DateOnly(2027, 1, 15),
            Instructions = "Pay at any bank or in your bank's app until the due date. After it, ask the store for a new boleto, please.",
        }));

        Assert.Equal("Pay at any bank or in your bank's app until the due date. After it, ask the", sent.At("charges[0].payment_method.boleto.instruction_lines.line_1"));
        Assert.Equal("store for a new boleto, please.", sent.At("charges[0].payment_method.boleto.instruction_lines.line_2"));
        Assert.Equal("2027-01-15", sent.At("charges[0].payment_method.boleto.due_date"));
    }

    [Fact]
    public async Task A_boleto_goes_with_the_neighborhood_as_the_locality()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto));

        Assert.Equal(
            """{"street":"Avenida Paulista","number":"1000","locality":"Bela Vista","city":"São Paulo","region":"SP","region_code":"SP","postal_code":"01310100","country":"BRA"}""",
            sent.At("charges[0].payment_method.boleto.holder.address"));
    }

    [Fact]
    public async Task An_authentication_made_elsewhere_goes_by_its_result()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.DebitCard, TestCharge.Token(TestCharge.Authentication)));
        const string At = "charges[0].payment_method.authentication_method";

        Assert.Equal("THREEDS", sent.At($"{At}.type"));
        Assert.Equal("05", sent.At($"{At}.eci"));
        Assert.Equal("AAABB2gHA1B5EFNjWQcDAAAAAAB=", sent.At($"{At}.cavv"));
        Assert.Equal("Uk5ZanBHcWw2RjRCbEN5dGtiMTB=", sent.At($"{At}.xid"));
        Assert.Equal("f38e6948-5388-41a6-bca4-b49723c19437", sent.At($"{At}.dstrans_id"));
        Assert.Equal("2.2.0", sent.At($"{At}.version"));
    }

    [Fact]
    public async Task An_authentication_PagBank_made_goes_by_its_id()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.DebitCard, TestCharge.Token(new CardAuthentication { Id = "3DS_15CB7893-4D23-44FA-97B7-AC1BE516D418" })));

        Assert.Equal("""{"type":"THREEDS","id":"3DS_15CB7893-4D23-44FA-97B7-AC1BE516D418"}""", sent.At("charges[0].payment_method.authentication_method"));
    }

    [Fact]
    public async Task What_PagBank_requires_is_asked_for_by_name()
    {
        await AssertMissing(TestCharge.Of(PaymentMethodType.DebitCard, TestCharge.Token()), "CardDetails.Authentication");
        await AssertMissing(TestCharge.Of(PaymentMethodType.Pix, customer: TestCharge.Customer(document: null)), "CreateChargeRequest.Customer.Document");
        await AssertMissing(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer(address: false)), "CreateChargeRequest.Customer.Address");
        await AssertMissing(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer("Rua das Flores, 12", complement: null)), "neighborhood");
    }

    [Fact]
    public async Task The_charge_of_a_refund_in_part_reads_partially_refunded()
    {
        Gateway.On("GET", "/charges/*", Answer("pagbank/charge-refunded-in-part"));

        Assert.Equal(PaymentStatus.PartiallyRefunded, (await Read("CHAR_D32A01A9-92A6-4755-B21D-7B6A1291F7AD")).Status);
    }
}
