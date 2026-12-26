using eQuantic.Mapper;
using eQuantic.Payment.Cielo.V3;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Models;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Payment.Cielo;

/// <summary>Registration entry point for the Cielo provider.</summary>
public static class CieloServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Cielo provider (E-commerce API 3.0), so callers depend only on the unified
    /// <c>IPaymentProvider</c>. Authentication uses the dual <c>MerchantId</c> + <c>MerchantKey</c> headers.
    /// </summary>
    public static PaymentBuilder AddCielo(this PaymentBuilder builder, Action<CieloOptions> configure, bool asDefault = false)
    {
        var options = new CieloOptions { MerchantId = string.Empty, MerchantKey = string.Empty };
        configure(options);

        if (string.IsNullOrWhiteSpace(options.MerchantId))
        {
            throw new ArgumentException("CieloOptions.MerchantId is required.", nameof(configure));
        }

        if (string.IsNullOrWhiteSpace(options.MerchantKey))
        {
            throw new ArgumentException("CieloOptions.MerchantKey is required.", nameof(configure));
        }

        // Register this assembly's eQuantic.Mapper mappers (idempotent for the factory itself).
        builder.Services.AddMappers(o => o.FromAssembly(typeof(CieloServiceCollectionExtensions).Assembly));

        builder.Services.AddHttpClient(CieloDefaults.V3HttpClientName, http =>
        {
            http.BaseAddress = BaseAddress(options);
            SetHeaders(http, options);
        });

        var info = new ProviderInfo(CieloDefaults.ProviderName, CieloDefaults.VersionString(CieloApiVersion.V3));
        return builder.AddProvider(
            info,
            sp => Create(sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(CieloDefaults.V3HttpClientName), options),
            asDefault);
    }

    /// <summary>
    /// Registers the Cielo provider with the options in the application's configuration, under
    /// <c>eQuanticPayment:Cielo</c>, or under <c>Cielo</c> in the section given to <c>AddPayments</c>:
    /// <c>MerchantId</c>, <c>MerchantKey</c>, <c>Version</c> (<c>3.0</c>, the only one), <c>BaseUrl</c>,
    /// <c>QueryBaseUrl</c> and <c>BoletoProvider</c>.
    /// <para>
    /// They are read when the host starts. With no <c>MerchantId</c> nor <c>MerchantKey</c>, the provider is left out. A setting that is missing,
    /// misspelt or cannot be used stops the start.
    /// </para>
    /// </summary>
    public static PaymentBuilder AddCielo(this PaymentBuilder builder)
    {
        builder.Services.AddMappers(o => o.FromAssembly(typeof(CieloServiceCollectionExtensions).Assembly));
        builder.Services.AddHttpClient(CieloDefaults.V3HttpClientName);

        return builder.AddConfiguredProvider(
            CieloDefaults.ProviderName,
            "Cielo",
            Enum.GetValues<CieloApiVersion>().Select(CieloDefaults.VersionString),
            Read,
            options => CieloDefaults.VersionString(options.Version),
            (sp, options) =>
            {
                var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(CieloDefaults.V3HttpClientName);
                http.BaseAddress ??= BaseAddress(options);
                SetHeaders(http, options);
                return Create(sp, http, options);
            });
    }

    private static CieloOptions Read(ProviderSettings settings)
    {
        var options = new CieloOptions
        {
            MerchantId = settings.Credential(nameof(CieloOptions.MerchantId)),
            MerchantKey = settings.Credential(nameof(CieloOptions.MerchantKey)),
        };
        options.Version = settings.Version(CieloDefaults.VersionString, options.Version);
        options.BaseUrl = settings.Address(nameof(CieloOptions.BaseUrl));
        options.QueryBaseUrl = settings.Address(nameof(CieloOptions.QueryBaseUrl));
        options.BoletoProvider = settings.Text(nameof(CieloOptions.BoletoProvider));
        return options;
    }

    // Transactional host (create/capture/void); GET consults use the query host as an absolute URI.
    private static Uri BaseAddress(CieloOptions options) => new(options.BaseUrl ?? CieloDefaults.BaseUrl);

    private static void SetHeaders(HttpClient http, CieloOptions options)
    {
        http.DefaultRequestHeaders.Add("MerchantId", options.MerchantId);
        http.DefaultRequestHeaders.Add("MerchantKey", options.MerchantKey);
        http.DefaultRequestHeaders.Add("Accept", "application/json");
    }

    private static CieloV3Provider Create(IServiceProvider sp, HttpClient http, CieloOptions options)
    {
        var client = new CieloClient(http, options.QueryBaseUrl ?? CieloDefaults.QueryBaseUrl);
        return new CieloV3Provider(client, sp.GetRequiredService<IMapperFactory>(), options);
    }
}
