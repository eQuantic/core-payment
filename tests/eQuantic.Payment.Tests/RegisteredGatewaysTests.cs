using System.Net;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Cielo;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Pagarme;
using eQuantic.Payment.Stripe;
using eQuantic.Payment.Tests.Contract;
using eQuantic.Payment.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace eQuantic.Payment.Tests;

/// <summary>What one registration sends has nothing of another's.</summary>
public class RegisteredGatewaysTests
{
    [Fact]
    public async Task Two_Stripe_versions_with_two_keys_each_send_their_own()
    {
        var handler = new StubHttpMessageHandler();
        var services = new ServiceCollection();
        services.AddPayments(payments => payments
            .AddStripe(options => { options.ApiKey = "sk_test_a"; options.Version = StripeApiVersion.V2024_06_20; })
            .AddStripe(options => { options.ApiKey = "sk_test_b"; options.Version = StripeApiVersion.V2026_09_30_Endive; }));
        services.AddHttpClient(StripeDefaults.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        await using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IPaymentProviderFactory>();
        var body = DocumentedAnswer.Read("stripe/payment-intent-pix").Body;
        handler.EnqueueJson(HttpStatusCode.OK, body).EnqueueJson(HttpStatusCode.OK, body);

        await factory.Get("stripe", "2024-06-20").Charges.CreateAsync(TestCharge.Of(Models.PaymentMethodType.Pix));
        await factory.Get("stripe", "2026-09-30.endive").Charges.CreateAsync(TestCharge.Of(Models.PaymentMethodType.Pix));

        // Header() fails on a header sent twice.
        Assert.Equal(["2024-06-20", "2026-09-30.endive"], Enumerable.Range(0, 2).Select(i => handler.Header(i, "Stripe-Version")));
        Assert.Equal(["Bearer sk_test_a", "Bearer sk_test_b"], Enumerable.Range(0, 2).Select(i => handler.Header(i, "Authorization")));
        Assert.All(handler.RequestPaths, path => Assert.Equal("https://api.stripe.com/v1/payment_intents", path));
    }

    [Fact]
    public async Task Cielos_boletos_go_to_the_bank_it_was_registered_with()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, DocumentedAnswer.Read("cielo/sale-boleto").Body);
        var services = new ServiceCollection();
        services.AddPayments(payments => payments.AddCielo(options =>
        {
            options.MerchantId = "id";
            options.MerchantKey = "key";
            options.BoletoProvider = "Bradesco2";
        }));
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => handler));
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<IPaymentProviderFactory>().Get("cielo").Charges.CreateAsync(TestCharge.Of(Models.PaymentMethodType.Boleto));

        Assert.Contains("\"Provider\":\"Bradesco2\"", handler.LastRequestBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pagarme_as_it_is_registered_sends_the_key_of_each_request()
    {
        var handler = new StubHttpMessageHandler();
        var services = new ServiceCollection();
        services.AddPayments(payments => payments.AddPagarme(options => options.ApiKey = "sk_test_a"));
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => handler));
        await using var provider = services.BuildServiceProvider();
        var pagarme = provider.GetRequiredService<IPaymentProviderFactory>().Get("pagarme");

        await pagarme.Charges.CreateAsync(TestCharge.Of(Models.PaymentMethodType.Pix));
        await pagarme.Refunds.CreateAsync(new RefundRequest { ChargeId = "ch_1", IdempotencyKey = "attempt-9:refund" });
        await pagarme.Refunds.CreateAsync(new RefundRequest { ChargeId = "ch_1" });

        Assert.Equal(["https://api.pagar.me/core/v5/orders", "https://api.pagar.me/core/v5/charges/ch_1", "https://api.pagar.me/core/v5/charges/ch_1"], handler.RequestPaths);
        Assert.Equal(["attempt-9:create", "attempt-9:refund", null], Enumerable.Range(0, 3).Select(i => handler.Header(i, "Idempotency-Key")));
    }
}
