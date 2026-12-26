using System.Text.Json;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Adyen;
using eQuantic.Payment.Asaas;
using eQuantic.Payment.Cielo;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Efi;
using eQuantic.Payment.MercadoPago;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Models.Results;
using eQuantic.Payment.Pagarme;
using eQuantic.Payment.PagSeguro;
using eQuantic.Payment.Stripe;
using eQuantic.Payment.Tests.Contract;
using eQuantic.Payment.Tests.Fakes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.Tests;

/// <summary>
/// Which gateway is the default, as an application finds out: a real host, with its settings file and its environment.
/// Nothing but the configuration changes from one gateway to another.
/// </summary>
[Collection(Deployment.TheEnvironment)]
public sealed class DefaultGatewayTests : IDisposable
{
    private const string Setting = "eQuanticPayment:Default";
    private const string Variable = "eQuanticPayment__Default";
    private const string PagarmeKey = "sk_test_pagarme_7f3a";
    private const string StripeKey = "sk_test_stripe_9c1e";

    private readonly string _folder = Directory.CreateTempSubdirectory("equantic-payment-").FullName;

    /// <summary>The registration every test but the ones about it shares. The code's own default is Pagar.me.</summary>
    private static void Gateways(PaymentBuilder payments) => payments
        .AddPagarme(o => o.ApiKey = PagarmeKey, asDefault: true)
        .AddStripe(o => o.ApiKey = StripeKey);

    /// <summary>The developer's code, the same whichever gateway answers.</summary>
    private sealed class Checkout(IPaymentProviderFactory payments)
    {
        public Task<PaymentResponse<Charge>> ChargeAsync()
            => payments.GetDefault().Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));

        public Task<PaymentResponse<Refund>> RefundAsync(PaymentResponse<Charge> charge)
            => payments.Get(charge.Provider.Name, charge.Provider.Version).Refunds.CreateAsync(new RefundRequest { ChargeId = charge.Data!.Id });
    }

    [Fact]
    public async Task The_setting_alone_moves_the_same_code_from_one_gateway_to_another()
    {
        var gateway = new DocumentedGateway()
            .On("POST", "/core/v5/orders", TestCharge.PagarmeOrder("order-pix"))
            .On("POST", "/v1/payment_intents", DocumentedAnswer.Read("stripe/payment-intent-pix"));

        foreach (var (setting, answers, path) in new[]
        {
            ("pagarme", "pagarme@v5", "/core/v5/orders"),
            ("stripe", "stripe@2025-04-30.basil", "/v1/payment_intents"),
        })
        {
            SettingsFile(setting);
            using var host = await StartAsync(gateway: gateway);

            var response = await host.Services.GetRequiredService<Checkout>().ChargeAsync();

            Assert.True(response.Success);
            Assert.Equal(answers, response.Provider.Key);
            Assert.Equal(path, gateway.Last.Path);
        }
    }

    [Fact]
    public async Task A_charge_made_before_the_switch_is_refunded_where_it_was_made()
    {
        var gateway = new DocumentedGateway()
            .On("POST", "/core/v5/orders", TestCharge.PagarmeOrder("order-pix"))
            .On("DELETE", "/core/v5/charges/*", DocumentedAnswer.Read("pagarme-v5/charge-canceled"));
        SettingsFile("pagarme");
        PaymentResponse<Charge> charge;
        using (var before = await StartAsync(gateway: gateway))
        {
            charge = await before.Services.GetRequiredService<Checkout>().ChargeAsync();
        }

        SettingsFile("stripe");
        using var after = await StartAsync(gateway: gateway);
        var refund = await after.Services.GetRequiredService<Checkout>().RefundAsync(charge);

        Assert.Equal("stripe", Default(after).Name);
        Assert.True(refund.Success);
        Assert.Equal("pagarme@v5", refund.Provider.Key);
        Assert.Equal($"/core/v5/charges/{charge.Data!.Id}", gateway.Last.Path);
    }

    [Theory]
    [InlineData("pagarme")]
    [InlineData("stripe")]
    [InlineData("mercadopago")]
    [InlineData("pagseguro")]
    [InlineData("cielo")]
    [InlineData("adyen")]
    [InlineData("asaas")]
    [InlineData("efi")]
    [InlineData("Stripe")]
    [InlineData(" stripe ")]
    public async Task Any_registered_gateway_can_be_named(string setting)
    {
        SettingsFile(setting);

        using var host = await StartAsync(services => services.AddPayments(payments => payments
            .AddPagarme(o => o.ApiKey = "key")
            .AddStripe(o => o.ApiKey = "key")
            .AddMercadoPago(o => o.AccessToken = "key")
            .AddPagSeguro(o => o.Token = "key")
            .AddCielo(o => { o.MerchantId = "id"; o.MerchantKey = "key"; })
            .AddAdyen(o => { o.ApiKey = "key"; o.MerchantAccount = "account"; })
            .AddAsaas(o => o.ApiKey = "key")
            .AddEfi(o => { o.ClientId = "id"; o.ClientSecret = "secret"; o.Version = EfiApiVersion.Cobrancas; })));

        Assert.Equal(setting.Trim().ToLowerInvariant(), Default(host).Name);
    }

    [Theory]
    [InlineData("stripe@2025-04-30.basil", "stripe@2025-04-30.basil")]
    [InlineData("stripe@2026-12-16.endive", "stripe@2026-12-16.endive")]
    [InlineData("Stripe@2025-04-30.Basil", "stripe@2025-04-30.basil")]
    // A name alone is the version registered last, as in Get("stripe").
    [InlineData("stripe", "stripe@2026-12-16.endive")]
    public async Task The_setting_can_name_a_version(string setting, string answers)
    {
        SettingsFile(setting);

        using var host = await StartAsync(services => services.AddPayments(payments => payments
            .AddPagarme(o => o.ApiKey = "key", asDefault: true)
            .AddStripe(o => { o.ApiKey = "key"; o.Version = StripeApiVersion.V2025_04_30_Basil; })
            .AddStripe(o => { o.ApiKey = "key"; o.Version = StripeApiVersion.V2026_12_16_Endive; })));

        Assert.Equal(answers, Default(host).Key);
        Assert.Equal("stripe@2026-12-16.endive", host.Services.GetRequiredService<IPaymentProviderFactory>().Get("stripe").Info.Key);
    }

    [Fact]
    public async Task The_environment_overrides_the_settings_file()
    {
        SettingsFile("pagarme");

        using var host = await StartAsync(environment: "stripe");

        Assert.Equal("stripe", Default(host).Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Without_the_setting_the_code_decides(string? setting)
    {
        SettingsFile(setting);

        using var marked = await StartAsync(services => services.AddPayments(payments => payments
            .AddPagarme(o => o.ApiKey = "key")
            .AddStripe(o => o.ApiKey = "key", asDefault: true)));
        using var unmarked = await StartAsync(services => services.AddPayments(payments => payments
            .AddPagarme(o => o.ApiKey = "key")
            .AddStripe(o => o.ApiKey = "key")));

        Assert.Equal("stripe", Default(marked).Name);
        Assert.Equal("pagarme", Default(unmarked).Name);
    }

    [Fact]
    public async Task A_variable_left_empty_is_no_choice()
    {
        SettingsFile("stripe");

        using var host = await StartAsync(environment: " ");

        Assert.Equal("pagarme", Default(host).Name);
    }

    [Fact]
    public async Task The_registration_can_give_another_section()
    {
        SettingsFile("pagarme", ("Checkout:Gateways:Default", "stripe"));

        using var host = await StartAsync((services, configuration) =>
            services.AddPayments(configuration.GetSection("Checkout:Gateways"), Gateways));

        Assert.Equal("stripe", Default(host).Name);
    }

    [Fact]
    public async Task The_section_given_is_the_only_one_read()
    {
        SettingsFile("stripe", ("Checkout:Gateways:Other", "value"));

        using var host = await StartAsync((services, configuration) =>
            services.AddPayments(configuration.GetSection("Checkout:Gateways"), Gateways));

        Assert.Equal("pagarme", Default(host).Name);
    }

    [Fact]
    public void A_program_with_no_host_gives_the_section()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new("Payments:Default", "stripe")]).Build();

        using var services = new ServiceCollection()
            .AddPayments(configuration.GetSection("Payments"), Gateways)
            .BuildServiceProvider();

        Assert.Equal("stripe", services.GetRequiredService<IPaymentProviderFactory>().GetDefault().Info.Name);
    }

    [Theory]
    [InlineData("cielo")]
    [InlineData("stripe@2026-12-16.endive")]
    [InlineData("stripe@")]
    [InlineData("@2025-04-30.basil")]
    public async Task A_default_that_is_not_registered_stops_the_start(string setting)
    {
        SettingsFile(setting);

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync());

        Assert.Contains($"'{Setting}'", error.Message, StringComparison.Ordinal);
        Assert.Contains("Registered: pagarme@v5, stripe@2025-04-30.basil.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_error_names_the_setting_of_the_section_given()
    {
        SettingsFile("stripe", ("Checkout:Gateways:Default", "cielo"));

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync((services, configuration) =>
            services.AddPayments(configuration.GetSection("Checkout:Gateways"), Gateways)));

        Assert.Contains("'Checkout:Gateways:Default'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_error_gives_no_credential_away()
    {
        const string Pasted = "sk_live_pasted_in_the_wrong_setting";
        SettingsFile(Pasted);

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync());

        Assert.All([Pasted, PagarmeKey, StripeKey], secret => Assert.DoesNotContain(secret, error.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Without_a_host_the_error_comes_with_the_factory()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new(Setting, "cielo")]).Build();
        using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddPayments(Gateways)
            .BuildServiceProvider();

        var error = Assert.Throws<OptionsValidationException>(services.GetRequiredService<IPaymentProviderFactory>);

        Assert.Contains($"'{Setting}'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_gateway_a_later_call_registers_can_be_the_default()
    {
        SettingsFile("stripe");

        using var host = await StartAsync(services => services
            .AddPayments(payments => payments.AddPagarme(o => o.ApiKey = "key", asDefault: true))
            .AddPayments(payments => payments.AddStripe(o => o.ApiKey = "key")));

        Assert.Equal("stripe", Default(host).Name);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Variable, null);
        Directory.Delete(_folder, recursive: true);
    }

    private static ProviderInfo Default(IHost host) => host.Services.GetRequiredService<IPaymentProviderFactory>().GetDefault().Info;

    /// <summary>Writes the application's <c>appsettings.json</c>, with no default when <paramref name="setting"/> is null.</summary>
    private void SettingsFile(string? setting, params (string Key, string Value)[] others)
    {
        var settings = others.ToDictionary(other => other.Key, other => other.Value);
        if (setting is not null)
        {
            settings[Setting] = setting;
        }

        File.WriteAllText(Path.Combine(_folder, "appsettings.json"), JsonSerializer.Serialize(settings));
    }

    private Task<IHost> StartAsync(string? environment = null, DocumentedGateway? gateway = null)
        => StartAsync((services, _) => services.AddPayments(Gateways), environment, gateway);

    private Task<IHost> StartAsync(Action<IServiceCollection> register)
        => StartAsync((services, _) => register(services));

    /// <summary>Starts the host every .NET application starts, in a folder with the settings file.</summary>
    private async Task<IHost> StartAsync(Action<IServiceCollection, IConfiguration> register, string? environment = null, DocumentedGateway? gateway = null)
    {
        Environment.SetEnvironmentVariable(Variable, environment);
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = _folder });
        register(builder.Services, builder.Configuration);
        builder.Services.AddSingleton<Checkout>();
        builder.Services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway ?? new DocumentedGateway()));

        var host = builder.Build();
        try
        {
            await host.StartAsync();
            return host;
        }
        catch
        {
            host.Dispose();
            throw;
        }
    }
}
