using System.Text.Json.Nodes;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Cielo;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Exceptions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Results;
using eQuantic.Payment.Pagarme;
using eQuantic.Payment.Stripe;
using eQuantic.Payment.Tests.Contract;
using eQuantic.Payment.Tests.Fakes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.Tests;

/// <summary>
/// The gateways an application has when its code gives no options: a real host, with its settings file and its
/// environment. The code of the application is the same in every test that does not say otherwise.
/// </summary>
[Collection(Deployment.TheEnvironment)]
public sealed class ConfiguredGatewaysTests : IDisposable
{
    private const string PagarmeKey = "sk_test_pagarme_7f3a";
    private const string StripeKey = "sk_test_stripe_9c1e";
    private const string Secret = "sk_live_a_secret_in_the_wrong_place_51Hx";

    private readonly Deployment _deployment = new();

    /// <summary>The developer's code, the same whichever gateway answers.</summary>
    private sealed class Checkout(IPaymentProviderFactory payments)
    {
        public Task<PaymentResponse<Charge>> ChargeAsync()
            => payments.GetDefault().Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));
    }

    // ---- From one gateway to another

    [Fact]
    public async Task The_settings_file_alone_moves_the_same_code_from_one_gateway_to_another()
    {
        foreach (var (settings, answers, host, key) in new[]
        {
            ($$"""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "{{PagarmeKey}}" } } }""", "pagarme@v5", "https://api.pagar.me", Basic(PagarmeKey)),
            ($$"""{ "eQuanticPayment": { "Stripe": { "ApiKey": "{{StripeKey}}" } } }""", "stripe@2025-04-30.basil", "https://api.stripe.com", $"Bearer {StripeKey}"),
        })
        {
            var gateway = Answering();
            _deployment.Settings(settings);
            using var application = await StartAsync(gateway);

            var response = await application.Services.GetRequiredService<Checkout>().ChargeAsync();

            Assert.True(response.Success, response.Error?.Message);
            Assert.Equal(answers, response.Provider.Key);
            Assert.Equal((host, key), (gateway.Last.Host, gateway.Last.Headers["Authorization"]));
        }
    }

    [Fact]
    public async Task The_environment_alone_moves_the_same_code_from_one_gateway_to_another()
    {
        foreach (var (variable, key, answers, sent) in new[]
        {
            ("eQuanticPayment__Pagarme__ApiKey", PagarmeKey, "pagarme@v5", Basic(PagarmeKey)),
            ("eQuanticPayment__Stripe__ApiKey", StripeKey, "stripe@2025-04-30.basil", $"Bearer {StripeKey}"),
        })
        {
            var gateway = Answering();
            _deployment.Variable(variable, key);
            using var application = await StartAsync(gateway);
            _deployment.Variable(variable, null);

            var response = await application.Services.GetRequiredService<Checkout>().ChargeAsync();

            Assert.True(response.Success, response.Error?.Message);
            Assert.Equal(answers, response.Provider.Key);
            Assert.Equal(sent, gateway.Last.Headers["Authorization"]);
        }
    }

    [Fact]
    public async Task The_default_chooses_among_the_gateways_with_credentials()
    {
        foreach (var (name, answers) in new[] { ("pagarme", "pagarme@v5"), ("stripe", "stripe@2026-12-16.endive") })
        {
            _deployment.Settings($$"""
                { "eQuanticPayment": {
                    "Default": "{{name}}",
                    "Pagarme": { "ApiKey": "{{PagarmeKey}}" },
                    "Stripe": { "ApiKey": "{{StripeKey}}", "Version": "2026-12-16.endive" } } }
                """);
            using var application = await StartAsync(Answering());

            var response = await application.Services.GetRequiredService<Checkout>().ChargeAsync();

            Assert.Equal(answers, response.Provider.Key);
        }
    }

    [Fact]
    public async Task The_environment_overrides_the_settings_file()
    {
        var gateway = Answering();
        _deployment
            .Settings("""{ "eQuanticPayment": { "Stripe": { "ApiKey": "sk_test_of_the_file" } } }""")
            .Variable("eQuanticPayment__Stripe__ApiKey", StripeKey);
        using var application = await StartAsync(gateway);

        await application.Services.GetRequiredService<Checkout>().ChargeAsync();

        Assert.Equal($"Bearer {StripeKey}", gateway.Last.Headers["Authorization"]);
    }

    /// <summary>All eight are registered every time, so this is also what leaves the other seven out.</summary>
    [Theory]
    [MemberData(nameof(ConfiguredGateways.Keys), MemberType = typeof(ConfiguredGateways))]
    public async Task Any_gateway_at_any_version_answers_when_it_is_the_one_configured(string key)
    {
        var contract = Gateways.Named(key);
        var (method, _, exchange) = contract.Creates[0];
        var gateway = new DocumentedGateway()
            .On("POST", "/oauth/token", DocumentedAnswer.Read("efi-pix/token"))
            .On("POST", "/v1/authorize", DocumentedAnswer.Read("efi-pix/token"));
        exchange.Answers(gateway);
        var settings = ConfiguredGateways.Required(key);
        settings["Version"] = $" {key.Split('@')[1].ToUpperInvariant()} ";
        settings["BoletoProvider"] = key.StartsWith("cielo", StringComparison.Ordinal) ? "BancoDoBrasil3" : null;
        _deployment.Settings(ConfiguredGateways.File(ConfiguredGateways.Section(key), settings));
        using var application = await StartAsync(gateway);
        var payments = application.Services.GetRequiredService<IPaymentProviderFactory>();

        var response = await payments.GetDefault().Charges.CreateAsync(TestCharge.Of(method));

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal(key, response.Provider.Key);
        Assert.Equal([key], payments.GetRegistered().Select(registered => registered.Key));
        Assert.Empty(_deployment.Log.Warnings);
    }

    [Theory]
    [InlineData("Pagarme", "pagarme@v5")]
    [InlineData("Stripe", "stripe@2025-04-30.basil")]
    [InlineData("MercadoPago", "mercadopago@payments")]
    [InlineData("PagSeguro", "pagseguro@orders")]
    [InlineData("Cielo", "cielo@3.0")]
    [InlineData("Adyen", "adyen@v71")]
    [InlineData("Asaas", "asaas@v3")]
    [InlineData("Efi", "efi@pix")]
    public async Task With_no_version_it_is_the_one_the_code_gets(string section, string key)
    {
        _deployment.Settings(ConfiguredGateways.File(section, ConfiguredGateways.Required(key)));

        using var application = await StartAsync();

        Assert.Equal([key], Registered(application));
    }

    // ---- Another section, or no host

    [Fact]
    public async Task The_section_given_is_the_only_one_read()
    {
        var gateway = Answering();
        _deployment.Settings($$"""
            { "Checkout": { "Gateways": { "Stripe": { "ApiKey": "{{StripeKey}}" } } },
              "eQuanticPayment": { "Stripe": { "ApiKey": "sk_test_other" }, "Pagarme": { "ApiKey": "sk_test_other" } } }
            """);
        using var application = await _deployment.StartAsync(
            (services, configuration) => services
                .AddPayments(configuration.GetSection("Checkout:Gateways"), ConfiguredGateways.All)
                .AddSingleton<Checkout>(),
            gateway);

        await application.Services.GetRequiredService<Checkout>().ChargeAsync();

        Assert.Equal($"Bearer {StripeKey}", gateway.Last.Headers["Authorization"]);
        Assert.Equal(["stripe@2025-04-30.basil"], Registered(application));
    }

    [Fact]
    public void A_program_with_no_host_gives_the_section()
    {
        using var services = Program([new("Payments:Stripe:ApiKey", StripeKey)]);

        Assert.Equal("stripe@2025-04-30.basil", services.GetRequiredService<IPaymentProviderFactory>().GetDefault().Info.Key);
    }

    [Fact]
    public void With_no_host_a_wrong_setting_is_found_when_the_gateways_are_first_asked_for()
    {
        using var services = Program([new("Payments:Cielo:MerchantId", "id")]);

        var error = Assert.Throws<OptionsValidationException>(services.GetRequiredService<IPaymentProviderFactory>);

        Assert.Contains("'Payments:Cielo:MerchantKey'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_configuration_at_all_the_error_says_where_it_goes()
    {
        using var services = new ServiceCollection().AddPayments(payments => payments.AddStripe()).BuildServiceProvider();

        var error = Assert.Throws<PaymentException>(services.GetRequiredService<IPaymentProviderFactory>().GetDefault);

        Assert.Contains("stripe was left out: 'eQuanticPayment:Stripe' has no credentials.", error.Message, StringComparison.Ordinal);
        Assert.Contains("IConfiguration", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_programs_built_from_the_same_registrations_keep_their_own_settings()
    {
        var registrations = new ServiceCollection().AddPayments(ConfiguredGateways.All);
        using var one = Build("Pagarme");
        using var other = Build("Stripe");

        Assert.Equal("pagarme", one.GetRequiredService<IPaymentProviderFactory>().GetDefault().Info.Name);
        Assert.Equal("stripe", other.GetRequiredService<IPaymentProviderFactory>().GetDefault().Info.Name);

        ServiceProvider Build(string section)
        {
            IServiceCollection services = new ServiceCollection();
            foreach (var registration in registrations)
            {
                services.Add(registration);
            }

            var configuration = new ConfigurationBuilder().AddInMemoryCollection([new($"eQuanticPayment:{section}:ApiKey", "key")]).Build();
            return services.AddSingleton<IConfiguration>(configuration).BuildServiceProvider();
        }
    }

    // ---- Left out

    [Theory]
    [InlineData("""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "key" } } }""")]
    [InlineData("""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "key" }, "Stripe": {} } }""")]
    [InlineData("""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "key" }, "Stripe": null } }""")]
    [InlineData("""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "key" }, "Stripe": [] } }""")]
    [InlineData("""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "key" }, "Stripe": { "ApiKey": "", "WebhookSecret": "  " } } }""")]
    // What is no credential can be in the settings of every environment, and asks for none.
    [InlineData("""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "key" }, "Stripe": { "ApiKey": "", "Version": "2026-12-16.endive", "WebhookTolerance": "00:01:00" } } }""")]
    [InlineData("""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "key" }, "Adyen": { "MerchantAccount": "Shop" }, "Efi": { "PixKey": "key", "Sandbox": true } } }""")]
    public async Task A_gateway_with_no_credentials_is_left_out(string settings)
    {
        _deployment.Settings(settings);

        using var application = await StartAsync();

        Assert.Equal(["pagarme@v5"], Registered(application));
        Assert.Throws<ProviderNotRegisteredException>(() => application.Services.GetRequiredService<IPaymentProviderFactory>().Get("stripe"));
        Assert.Throws<ProviderNotRegisteredException>(() => application.Services.GetRequiredKeyedService<IPaymentProvider>("stripe@2025-04-30.basil"));
    }

    [Fact]
    public async Task A_default_that_was_left_out_stops_the_start_and_says_why()
    {
        _deployment.Settings("""{ "eQuanticPayment": { "Default": "stripe", "Pagarme": { "ApiKey": "key" } } }""");

        var error = await RefusedAsync();

        Assert.Contains("'eQuanticPayment:Default'", error, StringComparison.Ordinal);
        Assert.Contains("Registered: pagarme@v5.", error, StringComparison.Ordinal);
        Assert.Contains("stripe was left out: 'eQuanticPayment:Stripe' has no credentials.", error, StringComparison.Ordinal);
        Assert.DoesNotContain("Cielo", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_every_gateway_left_out_the_default_says_so()
    {
        using var application = await StartAsync();

        var error = Assert.Throws<PaymentException>(application.Services.GetRequiredService<IPaymentProviderFactory>().GetDefault);

        Assert.All(
            ["Pagarme", "Stripe", "MercadoPago", "PagSeguro", "Cielo", "Adyen", "Asaas", "Efi"],
            section => Assert.Contains($"{section.ToLowerInvariant()} was left out: 'eQuanticPayment:{section}' has no credentials.", error.Message, StringComparison.Ordinal));
    }

    // ---- Part of what a gateway needs

    [Theory]
    [InlineData("Cielo", "MerchantId", "MerchantKey")]
    [InlineData("Cielo", "MerchantKey", "MerchantId")]
    [InlineData("Adyen", "ApiKey", "MerchantAccount")]
    [InlineData("Stripe", "WebhookSecret", "ApiKey")]
    [InlineData("Efi", "ClientSecret", "ClientId", "Certificate", "PixKey")]
    [InlineData("Efi", "Certificate:Password", "ClientId", "ClientSecret", "Certificate", "PixKey")]
    public async Task Part_of_what_a_gateway_needs_stops_the_start(string section, string given, params string[] missing)
    {
        _deployment.Variable($"eQuanticPayment__{section}__{given.Replace(":", "__", StringComparison.Ordinal)}", Secret);

        var error = await RefusedAsync();

        Assert.Contains($"'eQuanticPayment:{section}'", error, StringComparison.Ordinal);
        Assert.Contains($"lacks {string.Join(", ", missing.Select(name => $"'eQuanticPayment:{section}:{name}'"))}.", error, StringComparison.Ordinal);
        AssertNoSecret(error);
    }

    [Fact]
    public async Task Every_error_comes_at_once()
    {
        _deployment.Settings("""
            { "eQuanticPayment": {
                "Default": "pagseguro",
                "Efi": { "ClientId": "id" },
                "Cielo": { "MerchantKey": "key", "BoletoProvidr": "Bradesco2" },
                "Stripe": { "ApiKey": "key", "Version": "latest", "WebhookTolerance": "5" } } }
            """);

        var error = await RefusedAsync();

        Assert.All(
            [
                "eQuanticPayment:Efi:ClientSecret", "eQuanticPayment:Efi:Certificate", "eQuanticPayment:Efi:PixKey",
                "eQuanticPayment:Cielo:MerchantId", "eQuanticPayment:Cielo:BoletoProvidr",
                "eQuanticPayment:Stripe:Version", "eQuanticPayment:Stripe:WebhookTolerance",
                "eQuanticPayment:Default",
            ],
            path => Assert.Contains($"'{path}'", error, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_default_whose_own_settings_are_wrong_is_reported_for_them_alone()
    {
        _deployment.Settings("""{ "eQuanticPayment": { "Default": "cielo@3.0", "Cielo": { "MerchantId": "id" } } }""");

        var error = await RefusedAsync();

        Assert.Contains("'eQuanticPayment:Cielo:MerchantKey'", error, StringComparison.Ordinal);
        Assert.DoesNotContain("eQuanticPayment:Default", error, StringComparison.Ordinal);
    }

    // ---- Settings that cannot be used

    [Theory]
    [InlineData("Stripe", "ApiKye", "'eQuanticPayment:Stripe:ApiKye' is not a setting of 'eQuanticPayment:Stripe', which takes ApiKey, Version, BaseUrl, WebhookSecret, WebhookTolerance.")]
    [InlineData("Efi", "Certificate:File", "'eQuanticPayment:Efi:Certificate:File' is not a setting of 'eQuanticPayment:Efi:Certificate', which takes Path, Base64, Password.")]
    [InlineData("Stripe", "", "'eQuanticPayment:Stripe' takes settings of its own, such as 'eQuanticPayment:Stripe:ApiKey', and not a text.")]
    [InlineData("Efi", "Certificate", "'eQuanticPayment:Efi:Certificate' takes settings of its own, such as 'eQuanticPayment:Efi:Certificate:Path', and not a text.")]
    [InlineData("Stripe", "0", "'eQuanticPayment:Stripe:0' takes settings of its own, such as 'eQuanticPayment:Stripe:0:ApiKey', and not a text.")]
    [InlineData("Stripe", "ApiKey:Value", "'eQuanticPayment:Stripe:ApiKey' takes a text, and not settings of its own.")]
    [InlineData("Stripe", "Version", "'eQuanticPayment:Stripe:Version' takes one of: 2024-06-20, 2025-04-30.basil, 2026-09-30.endive, 2026-12-16.endive.")]
    [InlineData("Stripe", "BaseUrl", "'eQuanticPayment:Stripe:BaseUrl' takes an absolute web address, such as 'https://api.example.com/v1/'.")]
    [InlineData("Stripe", "WebhookTolerance", "'eQuanticPayment:Stripe:WebhookTolerance' takes a length of time as hours, minutes and seconds, 'hh:mm:ss'.")]
    [InlineData("Efi", "Sandbox", "'eQuanticPayment:Efi:Sandbox' takes 'true' or 'false'.")]
    [InlineData("Cielo", "QueryBaseUrl", "'eQuanticPayment:Cielo:QueryBaseUrl' takes an absolute web address, such as 'https://api.example.com/v1/'.")]
    [InlineData("Efi", "Certificate:Path", "'eQuanticPayment:Efi:Certificate:Path' names a file that is not there, or that the application may not see.")]
    [InlineData("Efi", "Certificate:Base64", "'eQuanticPayment:Efi:Certificate:Base64' takes the content of a PKCS #12 file (.p12 or .pfx) as Base64 text.")]
    public async Task A_setting_that_cannot_be_used_stops_the_start_and_its_value_is_nowhere(string section, string setting, string says)
    {
        var name = setting.Length == 0 ? section : $"{section}__{setting.Replace(":", "__", StringComparison.Ordinal)}";
        _deployment.Variable($"eQuanticPayment__{name}", Secret);

        var error = await RefusedAsync();

        Assert.Contains(says, error, StringComparison.Ordinal);
        AssertNoSecret(error);
    }

    [Theory]
    [InlineData("Efi", "Sandbox", "yes")]
    [InlineData("Efi", "Sandbox", "1")]
    [InlineData("Asaas", "BaseUrl", "api-sandbox.asaas.com")]
    [InlineData("Asaas", "BaseUrl", "/v3")]
    [InlineData("Asaas", "BaseUrl", "ftp://api.asaas.com/")]
    [InlineData("Asaas", "BaseUrl", "https://api.asaas.com/?key=1")]
    [InlineData("Stripe", "WebhookTolerance", "5")]
    [InlineData("Stripe", "WebhookTolerance", "5:00")]
    [InlineData("Stripe", "WebhookTolerance", "-00:05:00")]
    [InlineData("Stripe", "WebhookTolerance", "1:00:05:00")]
    [InlineData("Stripe", "WebhookTolerance", "five minutes")]
    // The enumeration's names, and versions that are not in the package.
    [InlineData("Stripe", "Version", "V2026_12_16_Endive")]
    [InlineData("Stripe", "Version", "2027-01-01.fig")]
    [InlineData("Stripe", "Version", "3")]
    [InlineData("Pagarme", "Version", "5")]
    [InlineData("Cielo", "Version", "V3")]
    public async Task A_value_of_another_kind_stops_the_start(string section, string setting, string value)
    {
        _deployment.Settings(ConfiguredGateways.File(section, new JsonObject { [setting] = value }));

        var error = await RefusedAsync();

        Assert.Contains($"'eQuanticPayment:{section}:{setting}' takes ", error, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ConfiguredGateways.Keys), MemberType = typeof(ConfiguredGateways))]
    public async Task The_versions_an_unknown_one_is_answered_with_have_every_one_there_is(string key)
    {
        var section = ConfiguredGateways.Section(key);
        _deployment.Settings(ConfiguredGateways.File(section, new JsonObject { ["Version"] = "none" }));

        var error = await RefusedAsync();

        var versions = error.Split($"'eQuanticPayment:{section}:Version' takes one of: ")[1].TrimEnd('.').Split(", ");
        Assert.Contains(key.Split('@')[1], versions);
    }

    [Fact]
    public async Task An_unknown_version_does_not_ask_for_what_another_needs()
    {
        _deployment.Settings("""{ "eQuanticPayment": { "Efi": { "ClientId": "id", "ClientSecret": "secret", "Version": "cobranca" } } }""");

        var error = await RefusedAsync();

        Assert.Contains("'eQuanticPayment:Efi:Version' takes one of: pix, cobrancas.", error, StringComparison.Ordinal);
        Assert.DoesNotContain("Certificate", error, StringComparison.Ordinal);
    }

    // ---- Two versions of one gateway

    [Fact]
    public async Task Two_versions_are_a_list_and_each_sends_its_own_key()
    {
        var gateway = Answering().On("POST", "/1/transactions", DocumentedAnswer.Read("pagarme-v4/transaction-paid"));
        _deployment
            .Settings("""{ "eQuanticPayment": { "Pagarme": [ { "Version": "v4", "ApiKey": "ak_test_four" }, { "Version": "v5", "ApiKey": "sk_test_of_the_file" } ] } }""")
            .Variable("eQuanticPayment__Pagarme__1__ApiKey", PagarmeKey);
        using var application = await StartAsync(gateway);
        var payments = application.Services.GetRequiredService<IPaymentProviderFactory>();

        await payments.Get("pagarme", "v4").Charges.CreateAsync(TestCharge.Of(PaymentMethodType.CreditCard));
        await payments.Get("pagarme", "v5").Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));

        Assert.Equal(["/1/transactions", "/core/v5/orders"], gateway.Sent.Select(sent => sent.Path));
        Assert.Equal("ak_test_four", gateway.Sent[0].At("api_key"));
        Assert.Equal(Basic(PagarmeKey), gateway.Sent[1].Headers["Authorization"]);
        Assert.Equal("pagarme@v5", payments.Get("pagarme").Info.Key);
    }

    [Fact]
    public async Task Two_Stripe_versions_in_the_configuration_each_send_their_own()
    {
        var gateway = Answering();
        _deployment.Settings("""
            { "eQuanticPayment": { "Stripe": [
                { "Version": "2024-06-20", "ApiKey": "sk_test_a" },
                { "Version": "2026-09-30.endive", "ApiKey": "sk_test_b" } ] } }
            """);
        using var application = await StartAsync(gateway);
        var payments = application.Services.GetRequiredService<IPaymentProviderFactory>();

        await payments.Get("stripe", "2024-06-20").Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));
        await payments.Get("stripe", "2026-09-30.endive").Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));

        Assert.Equal(["2024-06-20", "2026-09-30.endive"], gateway.Sent.Select(sent => sent.Headers["Stripe-Version"]));
        Assert.Equal(["Bearer sk_test_a", "Bearer sk_test_b"], gateway.Sent.Select(sent => sent.Headers["Authorization"]));
    }

    [Fact]
    public async Task An_item_with_no_credentials_is_left_out()
    {
        _deployment.Settings("""{ "eQuanticPayment": { "Pagarme": [ { "Version": "v4", "ApiKey": "" }, { "Version": "v5", "ApiKey": "key" } ] } }""");

        using var application = await StartAsync();

        Assert.Equal(["pagarme@v5"], Registered(application));
    }

    [Theory]
    [InlineData("""[ { "ApiKey": "a" }, { "ApiKey": "b" } ]""", "'eQuanticPayment:Stripe:0' and 'eQuanticPayment:Stripe:1' are the same version of stripe.")]
    [InlineData("""[ { "ApiKey": "a" }, { "ApiKey": "b", "Version": "2025-04-30.BASIL" } ]""", "'eQuanticPayment:Stripe:0' and 'eQuanticPayment:Stripe:1' are the same version of stripe.")]
    [InlineData("""{ "ApiKey": "a", "1": { "ApiKey": "b" } }""", "has both: 'eQuanticPayment:Stripe:1' and 'eQuanticPayment:Stripe:ApiKey'.")]
    [InlineData("""[ { "ApiKey": "a" }, { "WebhookSecret": "b", "Version": "2024-06-20" } ]""", "lacks 'eQuanticPayment:Stripe:1:ApiKey'.")]
    public async Task A_list_that_says_two_things_stops_the_start(string stripe, string says)
    {
        _deployment.Settings(ConfiguredGateways.File("Stripe", JsonNode.Parse(stripe)!));

        Assert.Contains(says, await RefusedAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "": "a" }""")]
    [InlineData("""{ "ApiKey": "a", "": "b" }""")]
    public async Task A_setting_with_no_name_is_not_an_item_of_a_list(string stripe)
    {
        _deployment.Settings(ConfiguredGateways.File("Stripe", JsonNode.Parse(stripe)!));

        Assert.Contains("'eQuanticPayment:Stripe:' is not a setting of 'eQuanticPayment:Stripe', which takes ApiKey,", await RefusedAsync(), StringComparison.Ordinal);
    }

    // ---- The options written in code

    [Fact]
    public async Task The_code_wins_and_the_log_says_that_the_section_is_not_read()
    {
        var gateway = Answering();
        _deployment.Settings($$"""
            { "eQuanticPayment": { "stripe": {
                "ApiKey": "{{Secret}}", "Version": "2026-12-16.endive", "BaseUrl": "https://elsewhere.example.com/", "Unknown": "{{Secret}}" } } }
            """);
        using var application = await _deployment.StartAsync(
            services => services.AddPayments(payments => payments.AddStripe(o => o.ApiKey = StripeKey)).AddSingleton<Checkout>(),
            gateway);

        var response = await application.Services.GetRequiredService<Checkout>().ChargeAsync();

        Assert.Equal("stripe@2025-04-30.basil", response.Provider.Key);
        Assert.Equal(("https://api.stripe.com", $"Bearer {StripeKey}"), (gateway.Last.Host, gateway.Last.Headers["Authorization"]));
        var warning = Assert.Single(_deployment.Log.Warnings);
        Assert.Contains("'eQuanticPayment:stripe' are not used", warning, StringComparison.Ordinal);
        AssertNoSecret(_deployment.Log.Text);
    }

    [Fact]
    public async Task A_section_of_a_gateway_the_code_does_not_register_is_the_applications_own()
    {
        _deployment.Settings("""{ "eQuanticPayment": { "Cielo": "anything", "Stripe": {}, "RetryAfter": 3 } }""");

        using var application = await _deployment.StartAsync(services => services.AddPayments(payments => payments.AddStripe(o => o.ApiKey = StripeKey)));

        Assert.Equal(["stripe@2025-04-30.basil"], Registered(application));
        Assert.Empty(_deployment.Log.Warnings);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_version_given_both_ways_is_the_codes_whichever_comes_first(bool codeFirst)
    {
        var gateway = Answering();
        _deployment.Settings("""
            { "eQuanticPayment": { "Stripe": [
                { "Version": "2025-04-30.basil", "ApiKey": "sk_test_not_used" },
                { "Version": "2026-12-16.endive", "ApiKey": "sk_test_configured" } ] } }
            """);
        using var application = await _deployment.StartAsync(
            services => services.AddPayments(payments =>
            {
                _ = codeFirst
                    ? payments.AddStripe(o => o.ApiKey = StripeKey).AddStripe()
                    : payments.AddStripe().AddStripe(o => o.ApiKey = StripeKey);
            }),
            gateway);
        var factory = application.Services.GetRequiredService<IPaymentProviderFactory>();

        await factory.Get("stripe", "2025-04-30.basil").Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));
        await factory.Get("stripe", "2026-12-16.endive").Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));

        Assert.Equal([$"Bearer {StripeKey}", "Bearer sk_test_configured"], gateway.Sent.Select(sent => sent.Headers["Authorization"]));
        Assert.Equal(2, factory.GetRegistered().Count);
        Assert.Contains("'eQuanticPayment:Stripe:0' are not used", Assert.Single(_deployment.Log.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_first_one_registered_is_the_default_wherever_its_options_are()
    {
        _deployment.Settings("""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "key" } } }""");

        using var configuredFirst = await StartAsync(payments => payments.AddCielo().AddPagarme().AddStripe(o => o.ApiKey = "key"));
        using var codeFirst = await StartAsync(payments => payments.AddStripe(o => o.ApiKey = "key").AddPagarme());
        using var marked = await StartAsync(payments => payments.AddPagarme().AddStripe(o => o.ApiKey = "key", asDefault: true));

        Assert.Equal(
            ["pagarme", "stripe", "stripe"],
            new[] { configuredFirst, codeFirst, marked }.Select(host => host.Services.GetRequiredService<IPaymentProviderFactory>().GetDefault().Info.Name));

        Task<IHost> StartAsync(Action<PaymentBuilder> register) => _deployment.StartAsync(services => services.AddPayments(register));
    }

    [Fact]
    public void An_empty_credential_in_code_is_refused_at_once_whatever_the_configuration_has()
        => Assert.Throws<ArgumentException>(() => new ServiceCollection().AddPayments(
            new ConfigurationBuilder().AddInMemoryCollection([new("Payments:Stripe:ApiKey", StripeKey)]).Build().GetSection("Payments"),
            payments => payments.AddStripe(o => o.ApiKey = string.Empty)));

    /// <summary>What an application adds to a gateway's client goes on working, an address of its own for a test included.</summary>
    [Fact]
    public async Task What_an_application_adds_to_a_gateways_client_still_applies()
    {
        var gateway = Answering();
        _deployment.Settings($$"""{ "eQuanticPayment": { "Pagarme": { "ApiKey": "{{PagarmeKey}}" } } }""");
        using var application = await _deployment.StartAsync(
            services => services
                .AddPayments(payments => payments.AddPagarme())
                .AddSingleton<Checkout>()
                .AddHttpClient(PagarmeDefaults.V5HttpClientName, http =>
                {
                    http.BaseAddress = new Uri("https://localhost:5001/core/v5/");
                    http.DefaultRequestHeaders.Add("X-Shop", "1");
                }),
            gateway);

        await application.Services.GetRequiredService<Checkout>().ChargeAsync();

        Assert.Equal(("https://localhost:5001", "1"), (gateway.Last.Host, gateway.Last.Headers["X-Shop"]));
    }

    // ---- A gateway of the developer's own

    private sealed record AcmeOptions(string Token, string Region, string? Note);

    [Fact]
    public async Task A_gateway_of_the_developers_own_takes_its_settings_the_same_way()
    {
        const string Settings = """{ "eQuanticPayment": { "Acme": { "Token": "key", "Region": "sa-1" } } }""";
        AcmeOptions? options = null;

        using (var application = await _deployment.Settings(Settings).StartAsync(Register))
        {
            Assert.Equal("acme@v1", application.Services.GetRequiredService<IPaymentProviderFactory>().Get("acme").Info.Key);
            Assert.Equal(new AcmeOptions("key", "sa-1", null), options);
        }

        _deployment.Settings("""{ "eQuanticPayment": { "Acme": { "Token": "key", "Region": "mars", "Note": "n", "Nota": "n" } } }""");
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => _deployment.StartAsync(Register));

        Assert.Contains("'eQuanticPayment:Acme:Region' takes a region of Acme's.", error.Message, StringComparison.Ordinal);
        Assert.Contains("'eQuanticPayment:Acme:Nota' is not a setting of 'eQuanticPayment:Acme', which takes Token, Region, Note.", error.Message, StringComparison.Ordinal);

        void Register(IServiceCollection services) => services.AddPayments(payments => payments.AddConfiguredProvider(
            "acme",
            "Acme",
            ["v1"],
            settings =>
            {
                var read = new AcmeOptions(settings.Credential("Token"), settings.Required("Region"), settings.Text("Note"));
                if (read.Region == "mars")
                {
                    settings.Refuse("Region", "takes a region of Acme's.");
                }

                return read;
            },
            _ => "v1",
            (_, read) =>
            {
                options = read;
                return new Acme();
            }));
    }

    private sealed class Acme : IPaymentProvider
    {
        public ProviderInfo Info { get; } = new("acme", "v1");

        public IChargeOperations Charges => throw new NotSupportedException();

        public IRefundOperations Refunds => throw new NotSupportedException();

        public ICustomerOperations Customers => throw new NotSupportedException();
    }

    public void Dispose() => _deployment.Dispose();

    private static string Basic(string key) => $"Basic {Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{key}:"))}";

    private static DocumentedGateway Answering() => new DocumentedGateway()
        .On("POST", "/core/v5/orders", TestCharge.PagarmeOrder("order-pix"))
        .On("POST", "/v1/payment_intents", DocumentedAnswer.Read("stripe/payment-intent-pix"));

    private static ServiceProvider Program(IEnumerable<KeyValuePair<string, string?>> settings)
        => new ServiceCollection()
            .AddPayments(new ConfigurationBuilder().AddInMemoryCollection(settings).Build().GetSection("Payments"), ConfiguredGateways.All)
            .BuildServiceProvider();

    private static IEnumerable<string> Registered(IHost host)
        => host.Services.GetRequiredService<IPaymentProviderFactory>().GetRegistered().Select(provider => provider.Key);

    /// <summary>Starts the application every test shares: it knows the eight gateways, and gives the options of none.</summary>
    private Task<IHost> StartAsync(DocumentedGateway? gateway = null)
        => _deployment.StartAsync(services => services.AddPayments(ConfiguredGateways.All).AddSingleton<Checkout>(), gateway ?? new DocumentedGateway());

    /// <summary>The error the application does not start with, whole, once it is sure that no value is in it nor in the log.</summary>
    private async Task<string> RefusedAsync()
    {
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync());
        AssertNoSecret(error.ToString());
        AssertNoSecret(_deployment.Log.Text);
        return error.Message;
    }

    private static void AssertNoSecret(string text) => Assert.DoesNotContain(Secret, text, StringComparison.OrdinalIgnoreCase);
}
