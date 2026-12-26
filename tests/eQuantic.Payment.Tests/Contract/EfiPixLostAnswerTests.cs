using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Efi;
using eQuantic.Payment.Efi.Pix;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>
/// The whole story of a retry: Efí does what it was asked, its answer is lost, and the consumer asks again. The Efí here
/// keeps what it is sent, so what is compared is what this package really writes, and what is counted is what exists.
/// </summary>
public class EfiPixLostAnswerTests
{
    private readonly EfiWithMemory _efi = new();
    private readonly IPaymentProvider _provider;

    public EfiPixLostAnswerTests()
    {
        var http = new HttpClient(_efi) { BaseAddress = new Uri(EfiDefaults.PixBaseUrl) };
        _provider = new EfiPixProvider(new EfiPixClient(http, new EfiTokenProvider(http, "id", "secret", EfiDefaults.PixTokenPath)), TestMapperFactory.Create(), "71cdf9ba-c695-4e3c-b010-abb521a3f1be");
    }

    public static TheoryData<string?, string?> Payers => new()
    {
        { "94271564656", "Order 9" },
        { "12.345.678/0001-95", "Cobrança dos serviços prestados." },
        { null, null },
    };

    [Theory]
    [MemberData(nameof(Payers))]
    public async Task One_charge_exists_after_the_retry(string? document, string? description)
    {
        var request = TestCharge.Of(PaymentMethodType.Pix, customer: TestCharge.Customer(document: document), description: description, pix: new PixDetails { ExpiresIn = TimeSpan.FromMinutes(30) });

        _efi.LosesTheNextAnswer = true;
        await Assert.ThrowsAsync<TaskCanceledException>(() => _provider.Charges.CreateAsync(request));
        var retried = await _provider.Charges.CreateAsync(request);
        var again = await _provider.Charges.CreateAsync(request);

        Assert.True(retried.Success, retried.Error?.Message);
        Assert.Equal(Assert.Single(_efi.Charges).Key, retried.Data!.Id);
        Assert.Equal(retried.Data.Id, again.Data!.Id);
        Assert.Equal(Money.Brl(150), retried.Data.Amount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(5000L)]
    [InlineData(10000L)] // sent twice, it would exceed the payment
    public async Task One_refund_exists_after_the_retry(long? cents)
    {
        var charge = (await _provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix))).Data!;
        _efi.Pay(charge.Id);
        var request = new RefundRequest { ChargeId = charge.Id, Amount = cents is { } amount ? Money.FromCents(amount) : null, IdempotencyKey = "attempt-9:refund" };

        _efi.LosesTheNextAnswer = true;
        await Assert.ThrowsAsync<TaskCanceledException>(() => _provider.Refunds.CreateAsync(request));
        var retried = await _provider.Refunds.CreateAsync(request);

        Assert.True(retried.Success, retried.Error?.Message);
        var made = Assert.Single(_efi.RefundsOf(charge.Id));
        Assert.Equal((string?)made!["id"], retried.Data!.Id);
        Assert.Equal(Money.FromCents(cents ?? 15000), retried.Data.Amount);
    }

    [Fact]
    public async Task Two_refunds_under_two_keys_are_two_refunds()
    {
        var charge = (await _provider.Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix))).Data!;
        _efi.Pay(charge.Id);

        foreach (var key in new[] { "attempt-9:refund", "attempt-10:refund", null, null })
        {
            var refund = await _provider.Refunds.CreateAsync(new RefundRequest { ChargeId = charge.Id, Amount = Money.Brl(5), IdempotencyKey = key });
            Assert.True(refund.Success, refund.Error?.Message);
        }

        Assert.Equal(4, _efi.RefundsOf(charge.Id).Count);
    }

    /// <summary>Efí by its documented rules: an id is used once, and what was made is read back by it.</summary>
    private sealed class EfiWithMemory : HttpMessageHandler
    {
        public Dictionary<string, JsonObject> Charges { get; } = [];

        /// <summary>The next request that makes something is done, and its answer never arrives.</summary>
        public bool LosesTheNextAnswer { get; set; }

        public JsonArray RefundsOf(string txid) => (JsonArray)Charges[txid]["pix"]![0]!["devolucoes"]!;

        public void Pay(string txid)
        {
            var charge = Charges[txid];
            charge["status"] = "CONCLUIDA";
            charge["pix"] = new JsonArray(new JsonObject
            {
                ["endToEndId"] = "E12345678202009091221" + txid[..11],
                ["txid"] = txid,
                ["valor"] = (string)charge["valor"]!["original"]!,
                ["devolucoes"] = new JsonArray(),
            });
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
            var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken)) as JsonObject;
            return (request.Method.Method, path) switch
            {
                ("POST", ["oauth", "token"]) => Documented("efi-pix/token"),
                ("PUT", ["v2", "cob", var txid]) => Charge(txid, body!),
                ("GET", ["v2", "cob", var txid]) => Charges.TryGetValue(txid, out var charge) ? Answer(200, charge) : Documented("efi-pix/cob-not-found"),
                ("PUT", ["v2", "pix", var payment, "devolucao", var id]) => Refund(payment, id, body!),
                _ => throw new InvalidOperationException($"{request.Method} {request.RequestUri}"),
            };
        }

        private HttpResponseMessage Charge(string txid, JsonObject body)
        {
            if (Charges.ContainsKey(txid))
            {
                return Documented("efi-pix/cob-txid-repeated");
            }

            body["txid"] = txid;
            body["status"] = "ATIVA";
            body["revisao"] = 0;
            body["calendario"]!["criacao"] = "2026-12-26T12:00:00.000Z";
            body["pixCopiaECola"] = "00020101021226830014BR.GOV.BCB.PIX";
            Charges[txid] = body;
            return Made(body);
        }

        private HttpResponseMessage Refund(string payment, string id, JsonObject body)
        {
            var paid = Charges.Values.Select(charge => charge["pix"]?[0]).Single(pix => (string?)pix?["endToEndId"] == payment)!;
            var refunds = (JsonArray)paid["devolucoes"]!;

            // The Central Bank's API refuses both and does not say which it looks at first: here, the one that hides the retry.
            if (refunds.Append(body).Sum(refund => Value(refund!)) > Value(paid))
            {
                return Answer(400, new JsonObject { ["nome"] = "valor_invalido", ["mensagem"] = "As devoluções excedem o valor do Pix" });
            }

            if (refunds.Any(refund => (string?)refund!["id"] == id))
            {
                return Documented("efi-pix/devolucao-id-repeated");
            }

            body["id"] = id;
            body["status"] = "EM_PROCESSAMENTO";
            refunds.Add(body);
            return Made(body);
        }

        private static decimal Value(JsonNode node) => decimal.Parse((string)node["valor"]!, System.Globalization.CultureInfo.InvariantCulture);

        private HttpResponseMessage Made(JsonNode body)
        {
            if (LosesTheNextAnswer)
            {
                LosesTheNextAnswer = false;
                throw new TaskCanceledException("The request timed out.");
            }

            return Answer(201, body);
        }

        private static HttpResponseMessage Documented(string name)
        {
            var answer = DocumentedAnswer.Read(name);
            return Answer(answer.Status, JsonNode.Parse(answer.Body)!);
        }

        private static HttpResponseMessage Answer(int status, JsonNode body)
            => new((HttpStatusCode)status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    }
}
