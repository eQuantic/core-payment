using System.Text.Json.Nodes;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Models.Results;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>
/// Efí's Pix API has no idempotency key, and both of its ids are the caller's: a retry under the same
/// <c>IdempotencyKey</c> has to repeat the id, and be answered with what the first try made.
/// </summary>
public class EfiPixRetryTests() : GatewayTest("efi@pix")
{
    private const string Key = "attempt-9:create";
    private const string RefundKey = "attempt-9:refund";
    private const string ChargeId = "7978c0c97ea847e78e8849634473c1f1";
    private const string Payment = "E12345678202009091221kkkkkkkkkkk";
    private const string Refusal = "idempotency_key_reused";

    // SHA-256 of "efi-pix:charge:attempt-9:create" and of "efi-pix:refund:attempt-9:refund", as shasum gives them.
    private const string KeysTxid = "cc7b33cdd00bd85076bde63d15b1fbc6";
    private const string KeysRefundId = "1129fd2df7dec29a27fd451254eb66ca";

    /// <summary>The charge <see cref="TestCharge"/> makes, as Efí reads it back.</summary>
    private static readonly DocumentedAnswer First = Answer("efi-pix/cob-active")
        .With("txid", KeysTxid)
        .With("valor.original", "150.00")
        .With("devedor", new JsonObject { ["cpf"] = "94271564656", ["nome"] = "Gorbadoc Oldbuck" })
        .With("solicitacaoPagador", "Order 9");

    private static readonly DocumentedAnswer Paid = Answer("efi-pix/cob-paid").With("txid", ChargeId);

    [Fact]
    public async Task The_same_key_gives_the_same_ids_and_another_key_gives_others()
    {
        Assert.Equal(await Txid(Key), await Txid(Key));
        Assert.Equal(await RefundId(RefundKey), await RefundId(RefundKey));

        Assert.NotEqual(await Txid(Key), await Txid("attempt-10:create"));
        Assert.NotEqual(await RefundId(RefundKey), await RefundId("attempt-10:refund"));

        // A key without its punctuation is another key.
        Assert.NotEqual(await Txid("a-1"), await Txid("a1"));
    }

    [Fact]
    public async Task A_charge_and_a_refund_under_one_key_never_share_an_id()
        => Assert.NotEqual(await Txid("attempt-9"), await RefundId("attempt-9"));

    /// <summary>A retry can cross an upgrade of the package: the ids of a key are part of its contract.</summary>
    [Fact]
    public async Task The_ids_of_a_key_never_change()
    {
        Assert.Equal(KeysTxid, await Txid(Key));
        Assert.Equal(KeysRefundId, await RefundId(RefundKey));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task With_no_key_every_call_has_an_id_of_its_own(string? key)
    {
        Assert.NotEqual(await Txid(key), await Txid(key));
        Assert.NotEqual(await RefundId(key), await RefundId(key));
    }

    // The Central Bank's Pix API: https://github.com/bacen/pix-api/blob/master/openapi.yaml (TxId, DevolucaoId).
    [Theory]
    [InlineData(null)]
    [InlineData("a")]
    [InlineData("pedido nº 42 / 2ª tentativa")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123")]
    public async Task Every_id_is_in_the_alphabet_and_the_length_Pix_takes(string? key)
    {
        Assert.Matches("^[a-zA-Z0-9]{26,35}$", await Txid(key));
        Assert.Matches("^[a-zA-Z0-9]{1,35}$", await RefundId(key));
    }

    [Fact]
    public async Task A_retried_charge_is_the_one_the_first_try_made()
    {
        Repeated(First);

        var response = await Create(TestCharge.Of(PaymentMethodType.Pix));

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal((KeysTxid, PaymentStatus.Pending), (response.Data!.Id, response.Data.Status));
        Assert.Equal(Money.Brl(150), response.Data.Amount);
        Assert.StartsWith("00020101", response.Data.Pix!.QrCode, StringComparison.Ordinal);
        Assert.Equal(First.Body, response.RawResponse);

        // Its image is asked for only where the read names its location, which the reference does not show.
        Assert.Null(response.Data.Pix.QrCodeImageUrl);
        Assert.Equal(["PUT", "GET"], Asked().Select(sent => sent.Method));
    }

    [Fact]
    public async Task A_retried_charge_has_its_image_when_the_read_names_its_location()
    {
        Repeated(First.With("loc", new JsonObject { ["id"] = 789 }));
        Gateway.On("GET", "/v2/loc/789/qrcode", Answer("efi-pix/qr-code"));

        var response = await Create(TestCharge.Of(PaymentMethodType.Pix));

        Assert.StartsWith("data:image/svg+xml;base64,", response.Data!.Pix!.QrCodeImageUrl, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_charge_paid_before_the_retry_reads_paid()
    {
        Repeated(First.With("status", "CONCLUIDA"));

        var response = await Create(TestCharge.Of(PaymentMethodType.Pix));

        Assert.Equal(PaymentStatus.Paid, response.Data!.Status);
    }

    /// <summary>A resilience handler on the client sends the same request again, with the same random id.</summary>
    [Fact]
    public async Task A_charge_with_no_key_that_the_pipeline_sent_twice_is_answered_too()
    {
        Gateway
            .On("PUT", "/v2/cob/*", Answer("efi-pix/cob-txid-repeated"))
            .On("GET", "/v2/cob/*", First);

        var response = await Create(Charge(key: null));

        Assert.True(response.Success, response.Error?.Message);
    }

    public static TheoryData<string, string, JsonNode?> WhatDiffers => new()
    {
        { "the amount", "valor.original", "200.00" },
        { "the expiry", "calendario.expiracao", "7200" },
        { "the payer's document", "devedor.cpf", "12345678909" },
        { "the payer's name", "devedor.nome", "Francisco da Silva" },
        { "the payer", "devedor", null },
        { "the description", "solicitacaoPagador", "Order 10" },
    };

    [Theory]
    [MemberData(nameof(WhatDiffers))]
    public async Task A_key_reused_for_another_charge_is_refused(string what, string path, JsonNode? first)
    {
        Repeated(First.With(path, first?.DeepClone()));

        var response = await Create(TestCharge.Of(PaymentMethodType.Pix));

        AssertRefused(response, Refusal, "charge");
        Assert.True(response.Data is null, $"{what} differs");
        Assert.Single(Asked(), sent => sent.Method == "PUT");
    }

    [Fact]
    public async Task A_charge_is_the_same_whatever_the_case_of_its_texts()
    {
        Repeated(First.With("devedor.nome", "GORBADOC OLDBUCK ").With("solicitacaoPagador", "order 9"));

        Assert.True((await Create(TestCharge.Of(PaymentMethodType.Pix))).Success);
    }

    /// <summary>It may be the first try, not there to read yet: nothing says the key was reused.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_id_used_and_not_found_is_what_Efi_said_of_it(bool asTheCentralBankSaysIt)
    {
        var problem = DocumentedAnswer.Refusal(404) with { Body = """{ "type": "https://pix.bcb.gov.br/api/v2/error/NaoEncontrado", "title": "Não Encontrado", "status": 404 }""" };
        Repeated(asTheCentralBankSaysIt ? problem : Answer("efi-pix/cob-not-found"));
        RefundRepeated(asTheCentralBankSaysIt ? problem : Answer("efi-pix/devolucao-not-found"));

        var charge = await Create(TestCharge.Of(PaymentMethodType.Pix));
        var refund = await Refund(500);

        AssertRefused(charge, "txid_duplicado", "Campo txid informado já foi utilizado em outra cobrança");
        AssertRefused(refund, "devolucao_id_duplicado", "O id informado já foi utilizado em outra devolução");
        Assert.Equal((409, 409), (charge.Error!.HttpStatusCode, refund.Error!.HttpStatusCode));
    }

    [Fact]
    public async Task A_first_charge_that_cannot_be_read_now_is_a_failure_to_retry()
    {
        Repeated(Answer("efi-pix/cob-active") with { Status = 500, Body = """{ "nome": "erro_aplicacao", "mensagem": "Ocorreu um erro" }""" });

        var response = await Create(TestCharge.Of(PaymentMethodType.Pix));

        AssertRefused(response, "erro_aplicacao", "Ocorreu um erro");
        Assert.Equal(500, response.Error!.HttpStatusCode);
    }

    [Theory]
    [InlineData(null, "110.00")]
    [InlineData(500L, "5.00")]
    public async Task A_refund_the_charge_already_lists_is_answered_and_not_sent_again(long? cents, string value)
    {
        Gateway.On("GET", $"/v2/cob/{ChargeId}", Paid
            .With("pix[0].devolucoes[0].id", KeysRefundId)
            .With("pix[0].devolucoes[0].valor", value));

        var response = await Refund(cents);

        AssertFirstRefund(response, value);
        Assert.DoesNotContain(Asked(), sent => sent.Method == "PUT");
    }

    [Theory]
    [InlineData(null, "110.00")]
    [InlineData(500L, "5.00")]
    public async Task A_refund_the_charge_does_not_list_yet_is_read_back(long? cents, string value)
    {
        RefundRepeated((Answer("efi-pix/devolucao") with { Status = 200 }).With("id", KeysRefundId).With("valor", value));

        AssertFirstRefund(await Refund(cents), value);
    }

    [Fact]
    public async Task A_refund_the_bank_refused_is_still_the_answer_to_its_key()
    {
        RefundRepeated(Answer("efi-pix/devolucao-refused").With("id", KeysRefundId).With("valor", "5.00"));

        Assert.Equal(PaymentStatus.Failed, (await Refund(500)).Data!.Status);
    }

    [Fact]
    public async Task A_key_reused_for_a_refund_of_another_amount_is_refused()
    {
        // Listed by the charge.
        Gateway.On("GET", $"/v2/cob/{ChargeId}", Paid
            .With("pix[0].devolucoes[0].id", KeysRefundId)
            .With("pix[0].devolucoes[0].valor", "7.00"));

        AssertRefused(await Refund(500), Refusal, "refund");
        Assert.DoesNotContain(Asked(), sent => sent.Method == "PUT");
    }

    [Fact]
    public async Task A_key_reused_for_another_refund_read_back_is_refused()
    {
        RefundRepeated((Answer("efi-pix/devolucao") with { Status = 200 }).With("valor", "7.89"));

        AssertRefused(await Refund(500), Refusal, "refund");
        Assert.Single(Asked(), sent => sent.Method == "PUT");
    }

    [Fact]
    public async Task What_Efi_refuses_comes_with_its_own_code_and_message()
    {
        Gateway.On("PUT", "/v2/cob/*", Answer("efi-pix/cob-key-invalid"));

        var response = await Create(TestCharge.Of(PaymentMethodType.Pix));

        AssertRefused(response, "chave_invalida", "A chave informada não faz referência à conta Efí autenticada");
        Assert.Equal(400, response.Error!.HttpStatusCode);
    }

    /// <summary>Efí refuses the <c>txid</c> as used, and reads <paramref name="first"/> by it.</summary>
    private void Repeated(DocumentedAnswer first) => Gateway
        .On("PUT", $"/v2/cob/{KeysTxid}", Answer("efi-pix/cob-txid-repeated"))
        .On("GET", $"/v2/cob/{KeysTxid}", first);

    /// <summary>Efí refuses the refund's id as used, and reads <paramref name="first"/> by it.</summary>
    private void RefundRepeated(DocumentedAnswer first) => Gateway
        .On("GET", $"/v2/cob/{ChargeId}", Paid)
        .On("PUT", $"/v2/pix/{Payment}/devolucao/{KeysRefundId}", Answer("efi-pix/devolucao-id-repeated"))
        .On("GET", $"/v2/pix/{Payment}/devolucao/{KeysRefundId}", first);

    /// <summary>What was sent, but for the token.</summary>
    private IEnumerable<SentRequest> Asked() => Gateway.Sent.Where(sent => sent.Method != "POST");

    private Task<PaymentResponse<Charge>> Create(CreateChargeRequest request) => Provider.Charges.CreateAsync(request);

    private Task<PaymentResponse<Refund>> Refund(long? cents, string? key = RefundKey) => Provider.Refunds.CreateAsync(new RefundRequest
    {
        ChargeId = ChargeId,
        Amount = cents is { } amount ? Money.FromCents(amount) : null,
        IdempotencyKey = key,
    });

    private static void AssertFirstRefund(PaymentResponse<Refund> response, string value)
    {
        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal((KeysRefundId, ChargeId, PaymentStatus.Processing), (response.Data!.Id, response.Data.ChargeId, response.Data.Status));
        Assert.Equal(value, response.Data.Amount!.Value.Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains(KeysRefundId, response.RawResponse!, StringComparison.Ordinal);
    }

    private static CreateChargeRequest Charge(string? key) => new()
    {
        Amount = Money.Brl(150),
        Method = PaymentMethodType.Pix,
        Customer = TestCharge.Customer(),
        Description = "Order 9",
        IdempotencyKey = key,
    };

    /// <summary>The id a new charge under <paramref name="key"/> is created with.</summary>
    private async Task<string> Txid(string? key)
    {
        Gateway.On("PUT", "/v2/cob/*", Answer("efi-pix/cob")).On("GET", "/v2/loc/789/qrcode", Answer("efi-pix/qr-code"));

        Assert.True((await Create(Charge(key))).Success);
        return LastId();
    }

    /// <summary>The id a new refund under <paramref name="key"/> is made with.</summary>
    private async Task<string> RefundId(string? key)
    {
        Gateway.On("GET", $"/v2/cob/{ChargeId}", Paid).On("PUT", $"/v2/pix/{Payment}/devolucao/*", Answer("efi-pix/devolucao"));

        Assert.True((await Refund(500, key)).Success);
        return LastId();
    }

    private string LastId() => Gateway.Sent.Last(sent => sent.Method == "PUT").Path.Split('/')[^1];
}
