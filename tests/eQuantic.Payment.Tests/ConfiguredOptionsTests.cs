using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Adyen;
using eQuantic.Payment.Asaas;
using eQuantic.Payment.Cielo;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Efi;
using eQuantic.Payment.MercadoPago;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Pagarme;
using eQuantic.Payment.PagSeguro;
using eQuantic.Payment.Stripe;
using eQuantic.Payment.Tests.Contract;
using eQuantic.Payment.Tests.Fakes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Payment.Tests;

/// <summary>
/// Each option means the same in the configuration as in code: the gateway is sent the same requests, to the same host,
/// with the same headers and the same body.
/// </summary>
public class ConfiguredOptionsTests
{
    private const string Certificate = "Certificate";
    private static readonly byte[] EfisCertificate = TestCertificate.Create("efi");

    /// <summary>A gateway with every option it has away from its default, in code and in the configuration.</summary>
    private static readonly Dictionary<string, (Action<PaymentBuilder> InCode, JsonObject Settings)> Cases = new()
    {
        ["pagarme@v5"] = (
            payments => payments.AddPagarme(o => { o.ApiKey = "sk_a"; o.BaseUrl = "https://proxy.test/core/v5/"; }),
            new() { ["ApiKey"] = "sk_a", ["BaseUrl"] = "https://proxy.test/core/v5/" }),
        ["pagarme@v4"] = (
            payments => payments.AddPagarme(o => { o.ApiKey = "ak_a"; o.Version = PagarmeApiVersion.V4; o.BaseUrl = "https://proxy.test/1/"; }),
            new() { ["ApiKey"] = "ak_a", ["Version"] = "v4", ["BaseUrl"] = "https://proxy.test/1/" }),
        ["stripe@2026-12-16.endive"] = (
            payments => payments.AddStripe(o => { o.ApiKey = "sk_a"; o.Version = StripeApiVersion.V2026_12_16_Endive; o.BaseUrl = "http://localhost:12111/v1/"; }),
            new() { ["ApiKey"] = "sk_a", ["Version"] = "2026-12-16.endive", ["BaseUrl"] = "http://localhost:12111/v1/" }),
        ["mercadopago@payments"] = (
            payments => payments.AddMercadoPago(o => { o.AccessToken = "TEST-a"; o.BaseUrl = "https://proxy.test/"; }),
            new() { ["AccessToken"] = "TEST-a", ["BaseUrl"] = "https://proxy.test/" }),
        ["mercadopago@orders"] = (
            payments => payments.AddMercadoPago(o => { o.AccessToken = "TEST-a"; o.Version = MercadoPagoApiVersion.Orders; }),
            new() { ["AccessToken"] = "TEST-a", ["Version"] = "orders" }),
        ["pagseguro@orders"] = (
            payments => payments.AddPagSeguro(o => { o.Token = "token"; o.BaseUrl = "https://sandbox.api.pagseguro.com/"; }),
            new() { ["Token"] = "token", ["BaseUrl"] = "https://sandbox.api.pagseguro.com/" }),
        ["cielo@3.0"] = (
            payments => payments.AddCielo(o =>
            {
                o.MerchantId = "id";
                o.MerchantKey = "key";
                o.BoletoProvider = "Bradesco2";
                o.BaseUrl = "https://apisandbox.cieloecommerce.cielo.com.br/";
                o.QueryBaseUrl = "https://apiquerysandbox.cieloecommerce.cielo.com.br/";
            }),
            new()
            {
                ["MerchantId"] = "id",
                ["MerchantKey"] = "key",
                ["BoletoProvider"] = "Bradesco2",
                ["BaseUrl"] = "https://apisandbox.cieloecommerce.cielo.com.br/",
                ["QueryBaseUrl"] = "https://apiquerysandbox.cieloecommerce.cielo.com.br/",
            }),
        ["adyen@v71"] = (
            payments => payments.AddAdyen(o => { o.ApiKey = "key"; o.MerchantAccount = "Shop"; o.BaseUrl = "https://shop-checkout-live.adyenpayments.com/"; }),
            new() { ["ApiKey"] = "key", ["MerchantAccount"] = "Shop", ["BaseUrl"] = "https://shop-checkout-live.adyenpayments.com/" }),
        ["asaas@v3"] = (
            payments => payments.AddAsaas(o => { o.ApiKey = "$aact_hmlg_a"; o.BaseUrl = AsaasDefaults.SandboxBaseUrl; }),
            new() { ["ApiKey"] = "$aact_hmlg_a", ["BaseUrl"] = AsaasDefaults.SandboxBaseUrl }),
        ["efi@pix"] = (
            payments => payments.AddEfi(o =>
            {
                o.ClientId = "id";
                o.ClientSecret = "secret";
                o.PixKey = "pix-key";
                o.Sandbox = true;
                o.Certificate = X509CertificateLoader.LoadPkcs12(EfisCertificate, null);
            }),
            new()
            {
                ["ClientId"] = "id",
                ["ClientSecret"] = "secret",
                ["PixKey"] = "pix-key",
                ["Sandbox"] = true,
                [Certificate] = new JsonObject { ["Base64"] = Convert.ToBase64String(EfisCertificate) },
            }),
        ["efi@cobrancas"] = (
            payments => payments.AddEfi(o => { o.ClientId = "id"; o.ClientSecret = "secret"; o.Version = EfiApiVersion.Cobrancas; o.BaseUrl = "https://proxy.test/"; o.Sandbox = true; }),
            new() { ["ClientId"] = "id", ["ClientSecret"] = "secret", ["Version"] = "cobrancas", ["BaseUrl"] = "https://proxy.test/", ["Sandbox"] = true }),
    };

    public static TheoryData<string> Keys => [.. Cases.Keys];

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task The_gateway_is_sent_the_same_from_the_configuration_as_from_the_code(string key)
    {
        var (inCode, settings) = Cases[key];

        var fromCode = await SentAsync(key, services => services.AddPayments(inCode));
        var configured = await SentAsync(key, services => Configured(services, key, settings));

        Assert.NotEmpty(fromCode);
        Assert.Equal(fromCode, configured);
    }

    /// <summary>In code, an address with no last slash loses its last segment. Nobody can want that of a setting.</summary>
    [Theory]
    [MemberData(nameof(Keys))]
    public async Task An_address_is_the_same_with_or_without_its_last_slash(string key)
    {
        var (_, settings) = Cases[key];
        var without = settings.DeepClone().AsObject();
        foreach (var name in new[] { "BaseUrl", "QueryBaseUrl" }.Where(without.ContainsKey))
        {
            without[name] = ((string)without[name]!).TrimEnd('/');
        }

        Assert.Equal(
            await SentAsync(key, services => Configured(services, key, settings)),
            await SentAsync(key, services => Configured(services, key, without)));
    }

    [Theory]
    [InlineData("""{ "ApiKey": "sk", "WebhookSecret": "whsec_a" }""", 4, null)]
    [InlineData("""{ "ApiKey": "sk", "WebhookSecret": "whsec_a" }""", 6, "timestamp_outside_tolerance")]
    [InlineData("""{ "ApiKey": "sk", "WebhookSecret": "whsec_a", "WebhookTolerance": "00:10:00" }""", 6, null)]
    [InlineData("""{ "ApiKey": "sk", "WebhookSecret": "whsec_b" }""", 4, "signature_invalid")]
    public void Stripes_notifications_are_verified_with_the_secret_and_the_tolerance_configured(string settings, int minutesAgo, string? refusal)
    {
        const string Event = """{ "id": "evt_1", "object": "event", "api_version": "2025-04-30.basil", "created": 1, "livemode": false, "type": "payment_intent.succeeded", "data": { "object": { "id": "pi_1", "object": "payment_intent", "amount": 1 } } }""";
        var now = DateTimeOffset.FromUnixTimeSeconds(1_770_000_000);
        var signed = now.AddMinutes(-minutesAgo).ToUnixTimeSeconds();
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData("whsec_a"u8, Encoding.UTF8.GetBytes($"{signed}.{Event}")));
        var services = new ServiceCollection().AddSingleton<TimeProvider>(new FixedClock(now));
        Configured(services, "stripe", JsonNode.Parse(settings)!);
        using var provider = services.BuildServiceProvider();

        var response = provider.GetRequiredService<IPaymentProviderFactory>().Get("stripe").Notifications.Verify(new NotificationRequest
        {
            Body = Event,
            Headers = new Dictionary<string, string> { ["Stripe-Signature"] = $"t={signed},v1={signature}" },
        });

        Assert.Equal(refusal, response.Error?.Code);
    }

    /// <summary>A secret a tool wrote with a line break is the secret, except for a password, which may end in a space.</summary>
    [Fact]
    public async Task A_credential_is_read_without_the_white_space_around_it()
        => Assert.Equal(
            await SentAsync("pagarme@v5", services => Configured(services, "pagarme@v5", new JsonObject { ["ApiKey"] = "sk_a" })),
            await SentAsync("pagarme@v5", services => Configured(services, "pagarme@v5", new JsonObject { ["ApiKey"] = " sk_a\n" })));

    private static void Configured(IServiceCollection services, string key, JsonNode settings)
    {
        var json = new MemoryStream(Encoding.UTF8.GetBytes(ConfiguredGateways.File(ConfiguredGateways.Section(key), settings.DeepClone())));
        services.AddPayments(new ConfigurationBuilder().AddJsonStream(json).Build().GetSection("eQuanticPayment"), ConfiguredGateways.All);
    }

    /// <summary>Everything a gateway is sent for a charge and for reading it, a line for each request.</summary>
    private static async Task<IReadOnlyList<string>> SentAsync(string key, Action<IServiceCollection> register)
    {
        var contract = Gateways.Named(key);
        var (method, id, exchange) = contract.Creates.FirstOrDefault(create => create.Method == PaymentMethodType.Boleto) is { Exchange: not null } boleto ? boleto : contract.Creates[0];
        var gateway = new DocumentedGateway()
            .On("POST", "/oauth/token", DocumentedAnswer.Read("efi-pix/token"))
            .On("POST", "/v1/authorize", DocumentedAnswer.Read("efi-pix/token"));
        exchange.Answers(gateway);
        contract.Read?.Answers(gateway);
        IServiceCollection services = new ServiceCollection();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        register(services);
        foreach (var name in new[] { EfiDefaults.PixTokenHttpClientName, EfiDefaults.PixApiHttpClientName })
        {
            // In code, the handler with the certificate takes the place of the defaults'.
            services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(() => gateway);
        }

        await using var provider = services.BuildServiceProvider();
        var payments = provider.GetRequiredService<IPaymentProviderFactory>().Get(key.Split('@')[0], key.Split('@')[1]);

        var response = await payments.Charges.CreateAsync(TestCharge.Of(method));
        Assert.True(response.Success, response.Error?.Message);
        if (contract.Read is not null)
        {
            await payments.Charges.GetAsync(contract.Creates[0].Id);
        }

        return
        [
            .. gateway.Sent.Select(sent =>
                $"{sent.Method} {sent.Host}{sent.Path}{sent.Query} {string.Join("; ", sent.Headers.OrderBy(header => header.Key, StringComparer.Ordinal).Select(header => $"{header.Key}={header.Value}"))} {sent.Body}"),
        ];
    }
}
