using System.Net.Http.Headers;
using eQuantic.Mapper;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.MercadoPago.Customers;
using eQuantic.Payment.MercadoPago.Orders;
using eQuantic.Payment.MercadoPago.Payments;
using eQuantic.Payment.Models;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Payment.MercadoPago;

public static class MercadoPagoServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Mercado Pago provider. The API surface (Payments or Orders) is selected by
    /// <see cref="MercadoPagoOptions.Version"/>, so callers depend only on the unified <c>IPaymentProvider</c>.
    /// </summary>
    public static PaymentBuilder AddMercadoPago(this PaymentBuilder builder, Action<MercadoPagoOptions> configure, bool asDefault = false)
    {
        var options = new MercadoPagoOptions { AccessToken = string.Empty };
        configure(options);

        if (string.IsNullOrWhiteSpace(options.AccessToken))
        {
            throw new ArgumentException("MercadoPagoOptions.AccessToken is required.", nameof(configure));
        }

        builder.Services.AddMappers(o => o.FromAssembly(typeof(MercadoPagoServiceCollectionExtensions).Assembly));

        var name = HttpClientName(options.Version);
        builder.Services.AddHttpClient(name, http =>
        {
            http.BaseAddress = BaseAddress(options);
            SetHeaders(http, options);
        });

        var info = new ProviderInfo(MercadoPagoDefaults.ProviderName, MercadoPagoDefaults.VersionString(options.Version));
        return builder.AddProvider(
            info,
            sp => Create(sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(name), options),
            asDefault);
    }

    /// <summary>
    /// Registers the Mercado Pago provider with the options in the application's configuration, under
    /// <c>eQuanticPayment:MercadoPago</c>, or under <c>MercadoPago</c> in the section given to <c>AddPayments</c>:
    /// <c>AccessToken</c>, <c>Version</c> (<c>payments</c>, the default, or <c>orders</c>) and <c>BaseUrl</c>.
    /// <para>
    /// They are read when the host starts. With no <c>AccessToken</c>, the provider is left out. A setting that is missing,
    /// misspelt or cannot be used stops the start. A list registers one version for each of its items.
    /// </para>
    /// </summary>
    public static PaymentBuilder AddMercadoPago(this PaymentBuilder builder)
    {
        builder.Services.AddMappers(o => o.FromAssembly(typeof(MercadoPagoServiceCollectionExtensions).Assembly));
        builder.Services.AddHttpClient(MercadoPagoDefaults.PaymentsHttpClientName);
        builder.Services.AddHttpClient(MercadoPagoDefaults.OrdersHttpClientName);

        return builder.AddConfiguredProvider(
            MercadoPagoDefaults.ProviderName,
            "MercadoPago",
            Enum.GetValues<MercadoPagoApiVersion>().Select(MercadoPagoDefaults.VersionString),
            Read,
            options => MercadoPagoDefaults.VersionString(options.Version),
            (sp, options) =>
            {
                var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName(options.Version));
                http.BaseAddress ??= BaseAddress(options);
                SetHeaders(http, options);
                return Create(sp, http, options);
            });
    }

    private static MercadoPagoOptions Read(ProviderSettings settings)
    {
        var options = new MercadoPagoOptions { AccessToken = settings.Credential(nameof(MercadoPagoOptions.AccessToken)) };
        options.Version = settings.Version(MercadoPagoDefaults.VersionString, options.Version);
        options.BaseUrl = settings.Address(nameof(MercadoPagoOptions.BaseUrl));
        return options;
    }

    private static string HttpClientName(MercadoPagoApiVersion version) => version switch
    {
        MercadoPagoApiVersion.Payments => MercadoPagoDefaults.PaymentsHttpClientName,
        MercadoPagoApiVersion.Orders => MercadoPagoDefaults.OrdersHttpClientName,
        _ => throw new ArgumentOutOfRangeException(nameof(version), version, "Unsupported Mercado Pago version."),
    };

    private static Uri BaseAddress(MercadoPagoOptions options) => new(options.BaseUrl ?? MercadoPagoDefaults.BaseUrl);

    private static void SetHeaders(HttpClient http, MercadoPagoOptions options)
    {
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.AccessToken);
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    private static IPaymentProvider Create(IServiceProvider sp, HttpClient http, MercadoPagoOptions options)
    {
        var mappers = sp.GetRequiredService<IMapperFactory>();
        var customers = new MercadoPagoCustomerClient(http);
        return options.Version == MercadoPagoApiVersion.Orders
            ? new MercadoPagoOrdersProvider(new MercadoPagoOrdersClient(http), customers, mappers)
            : new MercadoPagoPaymentsProvider(new MercadoPagoPaymentsClient(http), customers, mappers);
    }
}
