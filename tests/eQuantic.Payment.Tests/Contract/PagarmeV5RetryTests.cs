using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Pagarme;
using eQuantic.Payment.Pagarme.V5;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>
/// A retry on Pagar.me v5, as <c>https://docs.pagar.me/docs/o-que-é</c> has it: the key goes in <c>Idempotency-Key</c>,
/// a repeated one is answered with the first order whatever the body says, and one still in use with 409.
/// </summary>
public class PagarmeV5RetryTests() : GatewayTest("pagarme@v5")
{
    private const string Id = "ch_K2rJ5nlHwTE4qRDP";
    private const string Key = "attempt-9:create";
    private const string Header = "Idempotency-Key";
    private const string Orders = "/core/v5/orders";
    private const string Charge = $"/core/v5/charges/{Id}";
    private const string Reused = "idempotency_key_reused";
    private const string InUse = "idempotency_key_in_use";

    private static readonly DocumentedAnswer Conflict = DocumentedAnswer.Refusal(409);

    /// <summary>The order Pagar.me makes of <see cref="TestCharge"/>'s Pix: what its reference shows, for what was asked.</summary>
    private static DocumentedAnswer Order => TestCharge.PagarmeOrder("order-pix");

    private static DocumentedAnswer Captured => Answer("pagarme-v5/charge-captured").With("id", Id).With("amount", 15000).With("paid_amount", 15000);

    private static DocumentedAnswer Canceled => Answer("pagarme-v5/charge-canceled").With("id", Id).With("amount", 15000).With("canceled_amount", 15000);

    private static DocumentedAnswer PartlyRefunded(long canceledInAll)
        => Canceled.With("status", "paid").With("last_transaction.status", "partial_refunded").With("canceled_amount", canceledInAll);

    /// <summary>The four calls that move money, each with the endpoint it reaches and the answer to it.</summary>
    private static readonly Dictionary<string, (string Verb, string Path, DocumentedAnswer Answer, Func<IPaymentProvider, string?, Task<(bool Success, PaymentError? Error)>> Send)> Writes = new()
    {
        ["create"] = ("POST", Orders, Order, async (provider, key) => Outcome(await provider.Charges.CreateAsync(Pix(key)))),
        ["capture"] = ("POST", $"{Charge}/capture", Captured, async (provider, key) => Outcome(await provider.Charges.CaptureAsync(new CaptureRequest { ChargeId = Id, Amount = Money.Brl(150), IdempotencyKey = key }))),
        ["cancel"] = ("DELETE", Charge, Canceled, async (provider, key) => Outcome(await provider.Charges.CancelAsync(new CancelRequest { ChargeId = Id, IdempotencyKey = key }))),
        ["refund"] = ("DELETE", Charge, PartlyRefunded(500), async (provider, key) => Outcome(await provider.Refunds.CreateAsync(new RefundRequest { ChargeId = Id, Amount = Money.Brl(5), IdempotencyKey = key }))),
    };

    public static TheoryData<string> EveryWrite => new(Writes.Keys);

    public static TheoryData<string, string?> EveryWriteWithNoKey
    {
        get
        {
            var data = new TheoryData<string, string?>();
            foreach (var write in Writes.Keys)
            {
                data.Add(write, null);
                data.Add(write, "");
                data.Add(write, "  ");
            }

            return data;
        }
    }

    private static (bool Success, PaymentError? Error) Outcome<T>(PaymentResponse<T> response) => (response.Success, response.Error);

    private static CreateChargeRequest Pix(string? key, decimal amount = 150, string? reference = "order-9", string? customerId = null, string email = "buyer@example.com") => new()
    {
        Amount = Money.Brl(amount),
        Method = PaymentMethodType.Pix,
        CustomerId = customerId,
        Customer = customerId is null ? new CustomerRequest { Name = "Gorbadoc Oldbuck", Email = email, Document = "94271564656" } : null,
        ReferenceId = reference,
        IdempotencyKey = key,
    };

    [Theory]
    [MemberData(nameof(EveryWrite))]
    public async Task Every_write_carries_the_callers_key(string write)
    {
        var (verb, path, answer, send) = Writes[write];
        Gateway.On(verb, path, answer);

        var (success, error) = await send(Provider, Key);

        Assert.True(success, error?.Message);
        Assert.Equal(Key, Gateway.Last.Headers.GetValueOrDefault(Header));
    }

    [Theory]
    [MemberData(nameof(EveryWriteWithNoKey))]
    public async Task Without_a_key_no_header_is_sent(string write, string? key)
    {
        var (verb, path, answer, send) = Writes[write];
        Gateway.On(verb, path, answer);

        var (success, error) = await send(Provider, key);

        Assert.True(success, error?.Message);
        Assert.DoesNotContain(Header, Gateway.Last.Headers.Keys);
    }

    [Theory]
    [MemberData(nameof(EveryWrite))]
    public async Task A_first_request_still_running_is_a_failure_to_retry_with_the_same_key(string write)
    {
        var (verb, path, _, send) = Writes[write];
        Gateway.On(verb, path, Conflict);

        var (success, error) = await send(Provider, Key);

        Assert.False(success);
        Assert.Equal(InUse, error!.Code);
        Assert.Equal(409, error.HttpStatusCode);
        Assert.Contains("same key", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(EveryWrite))]
    public async Task A_409_to_a_call_with_no_key_says_nothing_about_keys(string write)
    {
        var (verb, path, _, send) = Writes[write];
        Gateway.On(verb, path, Conflict);

        var (success, error) = await send(Provider, null);

        Assert.False(success);
        Assert.Null(error!.Code);
        Assert.Equal(409, error.HttpStatusCode);
    }

    public static TheoryData<string, CreateChargeRequest> OtherCharges => new()
    {
        { "amount", Pix(Key, amount: 200) },
        { "reference", Pix(Key, reference: "order-10") },
        { "customer's e-mail", Pix(Key, email: "other@example.com") },
        { "customer's id", Pix(Key, customerId: "cus_other") },
        {
            "method", new CreateChargeRequest
            {
                Amount = Money.Brl(150),
                Method = PaymentMethodType.CreditCard,
                Customer = new CustomerRequest { Name = "Gorbadoc Oldbuck", Email = "buyer@example.com" },
                Card = TestCharge.Token(),
                ReferenceId = "order-9",
                IdempotencyKey = Key,
            }
        },
    };

    [Theory]
    [MemberData(nameof(OtherCharges))]
    public async Task A_key_that_made_another_charge_is_refused(string differs, CreateChargeRequest request)
    {
        Gateway.On("POST", Orders, Order);

        var response = await Provider.Charges.CreateAsync(request);

        Assert.False(response.Success, $"The {differs} differs, and the first charge was answered.");
        Assert.Equal(Reused, response.Error!.Code);
        Assert.Contains("or_56GXnk6T0eU88qMm", response.RawResponse, StringComparison.Ordinal);
    }

    /// <summary>A refusal of a charge that was made would have the consumer charge again, so only what is seen counts.</summary>
    [Fact]
    public async Task What_the_answer_does_not_say_is_not_a_difference()
    {
        foreach (var answer in new[]
        {
            Order.With("customer", null),
            Order.With("customer.email", null),
            Order.With("customer.email", " Buyer@Example.com"),
            Order.With("code", null),
            Order.With("amount", 0).With("charges[0].amount", 15000),
            Order.With("amount", 0).With("charges[0].amount", 0),
            Order.With("charges[0].payment_method", null).With("charges[0].last_transaction.transaction_type", null),
        })
        {
            var gateway = new DocumentedGateway().On("POST", Orders, answer);

            var response = await Gateways.Named("pagarme@v5").Build(gateway).Charges.CreateAsync(Pix(Key));

            Assert.True(response.Success, response.Error?.Message);
        }
    }

    [Fact]
    public async Task A_reference_longer_than_Pagarme_takes_is_not_compared()
    {
        var reference = new string('9', 60);
        Gateway.On("POST", Orders, Order.With("code", reference[..52]));

        var response = await Provider.Charges.CreateAsync(Pix(Key, reference: reference));

        Assert.True(response.Success, response.Error?.Message);
    }

    [Fact]
    public async Task Without_a_key_an_order_is_answered_as_it_is()
    {
        Gateway.On("POST", Orders, Order);

        var response = await Provider.Charges.CreateAsync(Pix(key: null, amount: 200));

        Assert.True(response.Success, response.Error?.Message);
    }

    [Theory]
    [InlineData("capture")]
    [InlineData("cancel")]
    [InlineData("refund")]
    public async Task An_answer_about_another_charge_is_a_key_used_elsewhere(string write)
    {
        var (verb, path, answer, send) = Writes[write];

        // Another charge's answer, and the order a create under the same key made.
        foreach (var other in new[] { answer.With("id", "ch_other"), Order })
        {
            var gateway = new DocumentedGateway().On(verb, path, other);

            var (success, error) = await send(Gateways.Named("pagarme@v5").Build(gateway), Key);

            Assert.False(success);
            Assert.Equal(Reused, error!.Code);
        }
    }

    /// <summary>Pagar.me says one key can go to several endpoints, and not that each of them keeps its own.</summary>
    [Theory]
    [InlineData("captured", 15000L, null)]
    [InlineData("captured", 15000L, 0L)]
    [InlineData("partial_capture", 3000L, null)]
    public async Task A_capture_answered_to_a_refund_or_a_cancel_is_a_key_used_elsewhere(string transaction, long paid, long? canceled)
    {
        Gateway.On("DELETE", Charge, Captured.With("last_transaction.status", transaction).With("paid_amount", paid).With("canceled_amount", canceled));

        AssertRefused(await Provider.Refunds.CreateAsync(new RefundRequest { ChargeId = Id, Amount = Money.Brl(5), IdempotencyKey = Key }), Reused, "request");
        AssertRefused(await Provider.Refunds.CreateAsync(new RefundRequest { ChargeId = Id, IdempotencyKey = Key }), Reused, "request");
        AssertRefused(await Provider.Charges.CancelAsync(new CancelRequest { ChargeId = Id, IdempotencyKey = Key }), Reused, "request");
    }

    /// <summary>The charge says that money is going back, or some already has, whatever its last transaction is.</summary>
    [Theory]
    [InlineData("processing", null)]
    [InlineData("canceled", null)]
    [InlineData("paid", 500L)]
    public async Task A_refund_that_only_the_charge_shows_is_never_taken_for_a_capture(string charge, long? canceled)
    {
        Gateway.On("DELETE", Charge, Captured.With("status", charge).With("canceled_amount", canceled));

        var response = await Provider.Refunds.CreateAsync(new RefundRequest { ChargeId = Id, Amount = Money.Brl(5), IdempotencyKey = Key });

        Assert.True(response.Success, response.Error?.Message);
    }

    /// <summary>The key may have captured it, and another call given it back since. The charge says that it is canceled.</summary>
    [Fact]
    public async Task A_capture_given_back_since_is_never_taken_for_another()
    {
        Gateway.On("POST", $"{Charge}/capture", Canceled.With("paid_amount", 15000));

        var response = await Provider.Charges.CaptureAsync(new CaptureRequest { ChargeId = Id, IdempotencyKey = Key });

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal(PaymentStatus.Refunded, response.Data!.Status);
    }

    [Fact]
    public async Task A_charge_answered_to_a_create_is_a_key_used_elsewhere()
    {
        Gateway.On("POST", Orders, Captured.With("code", "order-9").With("customer.email", "buyer@example.com"));

        AssertRefused(await Provider.Charges.CreateAsync(Pix(Key)), Reused, "request");
    }

    [Fact]
    public async Task A_larger_refund_under_the_same_key_is_refused()
    {
        Gateway.On("DELETE", Charge, PartlyRefunded(500));

        var response = await Provider.Refunds.CreateAsync(new RefundRequest { ChargeId = Id, Amount = Money.Brl(7), IdempotencyKey = Key });

        AssertRefused(response, Reused, "refund");
    }

    [Fact]
    public async Task A_larger_capture_under_the_same_key_is_refused()
    {
        Gateway.On("POST", $"{Charge}/capture", Captured.With("paid_amount", 3000));

        var response = await Provider.Charges.CaptureAsync(new CaptureRequest { ChargeId = Id, Amount = Money.Brl(50), IdempotencyKey = Key });

        AssertRefused(response, Reused, "capture");
    }

    /// <summary>With no amount the whole charge is asked for, and the key of a part of it did less.</summary>
    [Fact]
    public async Task The_whole_asked_under_the_key_of_a_part_is_refused()
    {
        Gateway.On("DELETE", Charge, PartlyRefunded(500)).On("POST", $"{Charge}/capture", Captured.With("paid_amount", 3000));

        AssertRefused(await Provider.Refunds.CreateAsync(new RefundRequest { ChargeId = Id, IdempotencyKey = Key }), Reused, "refund");
        AssertRefused(await Provider.Charges.CancelAsync(new CancelRequest { ChargeId = Id, IdempotencyKey = Key }), Reused, "request");
        AssertRefused(await Provider.Charges.CaptureAsync(new CaptureRequest { ChargeId = Id, IdempotencyKey = Key }), Reused, "capture");
    }

    [Theory]
    [InlineData(15000L, 15000L)]
    [InlineData(3000L, 3000L)] // captured in part, and all of that given back
    [InlineData(16000L, 15000L)] // a boleto paid for more than its charge
    [InlineData(null, 15000L)] // authorized and never captured
    [InlineData(null, null)]
    public async Task The_whole_given_back_is_never_taken_for_a_part(long? paid, long? canceled)
    {
        Gateway.On("DELETE", Charge, Canceled.With("paid_amount", paid).With("canceled_amount", canceled));

        var refund = await Provider.Refunds.CreateAsync(new RefundRequest { ChargeId = Id, IdempotencyKey = Key });
        var cancel = await Provider.Charges.CancelAsync(new CancelRequest { ChargeId = Id, IdempotencyKey = Key });

        Assert.True(refund.Success, refund.Error?.Message);
        Assert.True(cancel.Success, cancel.Error?.Message);
    }

    /// <summary>What was canceled is the total of the charge, so an earlier refund shows in it, and one still running may not.</summary>
    [Theory]
    [InlineData("partial_refunded", 500L, PaymentStatus.Refunded)]
    [InlineData("partial_refunded", 1200L, PaymentStatus.Refunded)]
    [InlineData("partial_refunded", null, PaymentStatus.Refunded)]
    [InlineData("partial_refunded", 0L, PaymentStatus.Refunded)]
    [InlineData("pending_refund", 300L, PaymentStatus.Processing)]
    [InlineData("error_on_refunding", 300L, PaymentStatus.Failed)]
    public async Task A_refund_made_as_asked_is_never_taken_for_another(string transaction, long? canceled, PaymentStatus expected)
    {
        Gateway.On("DELETE", Charge, PartlyRefunded(0).With("last_transaction.status", transaction).With("canceled_amount", canceled));

        var response = await Provider.Refunds.CreateAsync(new RefundRequest { ChargeId = Id, Amount = Money.Brl(5), IdempotencyKey = Key });

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal(expected, response.Data!.Status);
        Assert.Equal(Money.Brl(5), response.Data.Amount);
    }

    [Fact]
    public async Task What_Pagarme_refuses_under_a_key_is_its_own_refusal()
    {
        Gateway.On("POST", Orders, DocumentedAnswer.Refusal(422));

        var response = await Provider.Charges.CreateAsync(Pix(Key));

        Assert.False(response.Success);
        Assert.Null(response.Error!.Code);
        Assert.Equal(422, response.Error.HttpStatusCode);
    }

    [Theory]
    [InlineData(Key, 1)]
    [InlineData(null, 2)]
    public async Task A_charge_whose_answer_was_lost_is_made_once_when_it_has_a_key(string? key, int made)
    {
        var pagarme = new PagarmeThatLosesItsFirstAnswer();
        var provider = new PagarmeProviderV5(new PagarmeClientV5(new HttpClient(pagarme) { BaseAddress = new Uri(PagarmeDefaults.V5BaseUrl) }), TestMapperFactory.Create());

        await Assert.ThrowsAsync<HttpRequestException>(() => provider.Charges.CreateAsync(Pix(key)));
        var retried = await provider.Charges.CreateAsync(Pix(key));

        Assert.True(retried.Success, retried.Error?.Message);
        Assert.Equal(made, pagarme.Made.Count);
        Assert.Equal(made == 1 ? "ch_1" : "ch_2", retried.Data!.Id);
        Assert.Equal(pagarme.Bodies[0], pagarme.Bodies[1]);
    }

    /// <summary>Pagar.me as its page on idempotency describes it: an order for each key, or for each request with none.</summary>
    private sealed class PagarmeThatLosesItsFirstAnswer : HttpMessageHandler
    {
        private readonly Dictionary<string, string> _answers = new(StringComparer.Ordinal);

        public List<string> Made { get; } = [];

        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Bodies.Add(body);

            var key = request.Headers.TryGetValues(Header, out var values) ? values.Single() : Guid.NewGuid().ToString();
            if (!_answers.TryGetValue(key, out var answer))
            {
                var asked = JsonNode.Parse(body)!;
                Made.Add($"ch_{Made.Count + 1}");
                answer = _answers[key] = Order
                    .With("amount", (long)asked["items"]![0]!["amount"]!)
                    .With("charges[0].id", Made[^1])
                    .Body;
            }

            return Bodies.Count == 1
                ? throw new HttpRequestException("The answer was lost.")
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }
}
