using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>Pagar.me v5, as <c>https://docs.pagar.me/reference</c> has it.</summary>
public class PagarmeV5ContractTests() : GatewayTest("pagarme@v5")
{
    private const string Id = "ch_K2rJ5nlHwTE4qRDP";

    [Theory]
    [InlineData(PaymentMethodType.CreditCard, "credit_card")]
    [InlineData(PaymentMethodType.DebitCard, "debit_card")]
    public async Task A_long_description_is_cut_to_the_13_characters_a_statement_takes(PaymentMethodType method, string field)
    {
        var sent = await Sent(TestCharge.Of(method, description: "Assinatura mensal do plano profissional"));

        Assert.Equal("Assinatura me", sent.At($"payments[0].{field}.statement_descriptor"));
        Assert.Equal("Assinatura mensal do plano profissional", sent.At("items[0].description"));
    }

    [Theory]
    [InlineData("Avenida Paulista, 1000, Bela Vista", "1000, Avenida Paulista, Bela Vista")]
    [InlineData("Rua das Flores", "Rua das Flores")]
    [InlineData("Rua das Flores, Centro", "S/N, Rua das Flores, Centro")]
    [InlineData("375, Avenida General Justo, Centro", "375, Avenida General Justo, Centro")]
    public async Task The_address_line_goes_in_the_order_Pagarme_reads_it(string line, string expected)
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto, customer: TestCharge.Customer(line)));

        Assert.Equal(expected, sent.At("customer.address.line_1"));
        Assert.Equal("Sala 201", sent.At("customer.address.line_2"));
        Assert.Equal("01310100", sent.At("customer.address.zip_code"));
    }

    [Fact]
    public async Task An_item_has_a_code_even_with_no_reference()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Pix, reference: null));

        Assert.False(string.IsNullOrWhiteSpace(sent.At("items[0].code")));
        Assert.Null(sent.At("code"));
    }

    [Theory]
    [InlineData(PaymentMethodType.CreditCard, "credit_card")]
    [InlineData(PaymentMethodType.DebitCard, "debit_card")]
    public async Task A_card_goes_with_its_authentication(PaymentMethodType method, string field)
    {
        var sent = await Sent(TestCharge.Of(method, TestCharge.Token(TestCharge.Authentication)));
        var at = $"payments[0].{field}.authentication";

        Assert.Equal("threed_secure", sent.At($"{at}.type"));
        Assert.Equal("third_party", sent.At($"{at}.threed_secure.mpi"));
        Assert.Equal("05", sent.At($"{at}.threed_secure.eci"));
        Assert.Equal("AAABB2gHA1B5EFNjWQcDAAAAAAB=", sent.At($"{at}.threed_secure.cavv"));
        Assert.Equal("a24a5d87-b1a1-4aef-a37b-2f30b91274e6", sent.At($"{at}.threed_secure.transaction_id"));
        Assert.Equal("f38e6948-5388-41a6-bca4-b49723c19437", sent.At($"{at}.threed_secure.ds_transaction_id"));
        Assert.Equal("2.2.0", sent.At($"{at}.threed_secure.version"));
    }

    [Fact]
    public async Task An_authentication_Pagarme_made_goes_by_its_id()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Token(new CardAuthentication { Id = "3ds_abc" })));

        Assert.Equal("""{"mpi":"pagarme","transaction_id":"3ds_abc"}""", sent.At("payments[0].credit_card.authentication.threed_secure"));
    }

    [Fact]
    public async Task A_card_with_no_authentication_says_nothing_about_it()
        => Assert.Null((await Sent(TestCharge.Of(PaymentMethodType.CreditCard, TestCharge.Token()))).At("payments[0].credit_card.authentication"));

    [Fact]
    public async Task A_boleto_falls_due_at_the_end_of_its_day_and_its_instructions_fit()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto, boleto: new BoletoDetails { DueDate = new DateOnly(2027, 1, 15), Instructions = new string('a', 300) }));

        // 23:59:59 in UTC is still the 15th in Brazil. Midnight would be the evening of the 14th.
        Assert.StartsWith("2027-01-15T23:59:59", sent.At("payments[0].boleto.due_at"), StringComparison.Ordinal);
        Assert.Equal(256, sent.At("payments[0].boleto.instructions")!.Length);
    }

    [Fact]
    public async Task A_customer_Pagarme_already_has_goes_by_its_id()
    {
        Gateway.On("POST", "/core/v5/orders", Answer("pagarme-v5/order-pix"));
        var response = await Provider.Charges.CreateAsync(new CreateChargeRequest { Amount = Money.Brl(150), Method = PaymentMethodType.Pix, CustomerId = "cus_x4nz0P4SbOTA0KBZ" });

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal("cus_x4nz0P4SbOTA0KBZ", Gateway.Last.At("customer_id"));
        Assert.Null(Gateway.Last.At("customer"));
    }

    [Theory]
    [InlineData("canceled", "refunded", PaymentStatus.Refunded)]
    [InlineData("canceled", "voided", PaymentStatus.Refunded)]
    [InlineData("paid", "partial_refunded", PaymentStatus.Refunded)]
    [InlineData("paid", "partial_void", PaymentStatus.Refunded)]
    [InlineData("paid", "waiting_cancellation", PaymentStatus.Processing)]
    [InlineData("paid", "pending_refund", PaymentStatus.Processing)]
    [InlineData("paid", "error_on_refunding", PaymentStatus.Failed)]
    [InlineData("paid", "error_on_voiding", PaymentStatus.Failed)]
    [InlineData("canceled", null, PaymentStatus.Refunded)]
    [InlineData("pending", null, PaymentStatus.Processing)]
    [InlineData("failed", null, PaymentStatus.Failed)]
    public async Task A_refund_says_what_became_of_the_refund(string charge, string? transaction, PaymentStatus expected)
    {
        Gateway.On("DELETE", $"/core/v5/charges/{Id}", Answer("pagarme-v5/charge-canceled").With("id", Id).With("status", charge).With("last_transaction.status", transaction));

        var refund = await Refunded(Id, Money.Brl(5));

        Assert.Equal(expected, refund.Status);
        Assert.Equal(transaction ?? charge, refund.ProviderStatus);
        Assert.Equal(Money.Brl(5), refund.Amount);
    }

    [Fact]
    public async Task Metadata_that_is_not_text_does_not_lose_the_charge()
    {
        Gateway.On("GET", $"/core/v5/charges/{Id}", Answer("pagarme-v5/order-pix").Part("charges[0]").With("metadata", new System.Text.Json.Nodes.JsonObject { ["order"] = 9, ["gift"] = true }));

        var charge = await Read(Id);

        Assert.Equal("9", charge.Metadata!["order"]);
        Assert.Equal("true", charge.Metadata["gift"]);
    }

    [Fact]
    public async Task An_order_needs_a_customer_or_the_id_of_one()
        => await AssertMissing(new CreateChargeRequest { Amount = Money.Brl(150), Method = PaymentMethodType.Pix }, "CreateChargeRequest.Customer");

    [Fact]
    public async Task A_boleto_says_which_link_is_its_pdf_and_which_its_page()
    {
        Gateway.On("GET", $"/core/v5/charges/{Id}", Answer("pagarme-v5/order-boleto").Part("charges[0]").With("last_transaction.pdf", "https://api.pagar.me/boleto.pdf").With("last_transaction.url", "https://api.pagar.me/boleto"));

        var boleto = (await Read(Id)).Boleto!;

        Assert.Equal(("https://api.pagar.me/boleto.pdf", "https://api.pagar.me/boleto.pdf", "https://api.pagar.me/boleto"), (boleto.Url, boleto.PdfUrl, boleto.HostedUrl));
    }
}

/// <summary>Pagar.me v4, as <c>https://docs.pagar.me/v4/reference</c> has it.</summary>
public class PagarmeV4ContractTests() : GatewayTest("pagarme@v4")
{
    [Theory]
    [InlineData("5511999998888", "+5511999998888")]
    [InlineData("+55 (11) 99999-8888", "+5511999998888")]
    [InlineData("(11) 99999-8888", "+5511999998888")]
    [InlineData("1133334444", "+551133334444")]
    [InlineData("+1 415 555 0132", "+14155550132")]
    public async Task The_phone_goes_with_its_country_code(string phone, string expected)
        => Assert.Equal(expected, (await Sent(TestCharge.Of(PaymentMethodType.Pix, customer: TestCharge.Customer(phone: phone)))).At("customer.phone_numbers[0]"));

    [Fact]
    public async Task A_card_goes_with_everything_the_antifraud_requires()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.CreditCard));

        Assert.Equal("br", sent.At("customer.country"));
        Assert.Equal("""{"street":"Avenida Paulista","street_number":"1000","complementary":"Sala 201","neighborhood":"Bela Vista","city":"São Paulo","state":"sp","zipcode":"01310100","country":"br"}""", sent.At("billing.address"));
        Assert.Equal("Gorbadoc Oldbuck", sent.At("billing.name"));
        Assert.Equal("""{"id":"order-9","title":"Order 9","unit_price":15000,"quantity":1,"tangible":false}""", sent.At("items[0]"));
    }

    [Fact]
    public async Task A_boleto_falls_due_on_the_day_given_and_its_instructions_fit()
    {
        var sent = await Sent(TestCharge.Of(PaymentMethodType.Boleto, boleto: new BoletoDetails { DueDate = new DateOnly(2027, 1, 15), Instructions = new string('a', 300) }));

        Assert.Equal("2027-01-15", sent.At("boleto_expiration_date"));
        Assert.Equal(255, sent.At("boleto_instructions")!.Length);
    }

    [Theory]
    [InlineData("refunded", 10000, PaymentStatus.Refunded)]
    [InlineData("paid", 500, PaymentStatus.Refunded)]
    [InlineData("pending_refund", 0, PaymentStatus.Processing)]
    [InlineData("refused", 0, PaymentStatus.Failed)]
    public async Task A_refund_says_what_became_of_the_refund(string status, int refunded, PaymentStatus expected)
    {
        Gateway.On("POST", "/1/transactions/1830855/refund", Answer("pagarme-v4/transaction-refunded").With("status", status).With("refunded_amount", refunded));

        var refund = await Refunded("1830855", Money.Brl(5));

        Assert.Equal(expected, refund.Status);
        Assert.Equal(Money.Brl(5), refund.Amount);
    }

    [Fact]
    public async Task A_charge_whose_refund_is_on_its_way_is_not_yet_refunded()
    {
        Gateway.On("GET", "/1/transactions/1830855", Answer("pagarme-v4/transaction-paid").With("status", "pending_refund"));

        Assert.Equal(PaymentStatus.Processing, (await Read("1830855")).Status);
    }

    [Fact]
    public async Task A_customer_goes_with_country_and_phone_as_on_a_charge()
    {
        Gateway.On("POST", "/1/customers", Answer("pagarme-v4/transaction-paid").Part("customer"));

        var response = await Provider.Customers.CreateAsync(TestCharge.Customer(phone: "(11) 99999-8888"));

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal("br", Gateway.Last.At("country"));
        Assert.Equal("""["+5511999998888"]""", Gateway.Last.At("phone_numbers"));
    }

    [Fact]
    public async Task A_charge_that_was_split_is_read()
    {
        // An id as the reference shows one, which is text.
        var rule = System.Text.Json.Nodes.JsonNode.Parse("""{ "object": "split_rule", "id": "sr_ck5gv9dr3005di96euc53hcsc", "recipient_id": "re_ck5gv9dr3005di96euc53hcsc", "percentage": 100 }""");
        Gateway.On("GET", "/1/transactions/1830855", Answer("pagarme-v4/transaction-paid").With("split_rules", new System.Text.Json.Nodes.JsonArray(rule)));

        Assert.Equal(PaymentStatus.Paid, (await Read("1830855")).Status);
    }
}
