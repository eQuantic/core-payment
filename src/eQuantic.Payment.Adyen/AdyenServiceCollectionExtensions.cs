using System.Net.Http.Headers;
using eQuantic.Mapper;
using eQuantic.Payment.Adyen.V71;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Models;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Payment.Adyen;

public static class AdyenServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Adyen Checkout provider, so callers depend only on the unified <c>IPaymentProvider</c>.
    /// Authentication uses the <c>X-API-Key</c> header; the merchant account is sent as a body field on every request.
    /// </summary>
    public static PaymentBuilder AddAdyen(this PaymentBuilder builder, Action<AdyenOptions> configure, bool asDefault = false)
    {
        var options = new AdyenOptions { ApiKey = string.Empty, MerchantAccount = string.Empty };
        configure(options);

        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new ArgumentException("AdyenOptions.ApiKey is required.", nameof(configure));
        }

        if (string.IsNullOrWhiteSpace(options.MerchantAccount))
        {
            throw new ArgumentException("AdyenOptions.MerchantAccount is required.", nameof(configure));
        }

        // Register this assembly's eQuantic.Mapper mappers (idempotent for the factory itself).
        builder.Services.AddMappers(o => o.FromAssembly(typeof(AdyenServiceCollectionExtensions).Assembly));

        builder.Services.AddHttpClient(AdyenDefaults.HttpClientName, http =>
        {
            http.BaseAddress = BaseAddress(options);
            SetHeaders(http, options);
        });

        var info = new ProviderInfo(AdyenDefaults.ProviderName, AdyenDefaults.VersionString(options.Version));
        return builder.AddProvider(
            info,
            sp => Create(sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(AdyenDefaults.HttpClientName), options),
            asDefault);
    }

    /// <summary>
    /// Registers the Adyen provider with the options in the application's configuration, under
    /// <c>eQuanticPayment:Adyen</c>, or under <c>Adyen</c> in the section given to <c>AddPayments</c>:
    /// <c>ApiKey</c>, <c>MerchantAccount</c>, <c>Version</c> (<c>v71</c>, the only one) and <c>BaseUrl</c>,
    /// Adyen's test environment unless it says otherwise.
    /// <para>
    /// They are read when the host starts. With no <c>ApiKey</c>, the provider is left out. A setting that is missing,
    /// misspelt or cannot be used stops the start.
    /// </para>
    /// </summary>
    public static PaymentBuilder AddAdyen(this PaymentBuilder builder)
    {
        builder.Services.AddMappers(o => o.FromAssembly(typeof(AdyenServiceCollectionExtensions).Assembly));
        builder.Services.AddHttpClient(AdyenDefaults.HttpClientName);

        return builder.AddConfiguredProvider(
            AdyenDefaults.ProviderName,
            "Adyen",
            Enum.GetValues<AdyenApiVersion>().Select(AdyenDefaults.VersionString),
            Read,
            options => AdyenDefaults.VersionString(options.Version),
            (sp, options) =>
            {
                var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(AdyenDefaults.HttpClientName);
                http.BaseAddress ??= BaseAddress(options);
                SetHeaders(http, options);
                return Create(sp, http, options);
            });
    }

    private static AdyenOptions Read(ProviderSettings settings)
    {
        var options = new AdyenOptions
        {
            ApiKey = settings.Credential(nameof(AdyenOptions.ApiKey)),
            MerchantAccount = settings.Required(nameof(AdyenOptions.MerchantAccount)),
        };
        options.Version = settings.Version(AdyenDefaults.VersionString, options.Version);
        options.BaseUrl = settings.Address(nameof(AdyenOptions.BaseUrl));
        return options;
    }

    private static Uri BaseAddress(AdyenOptions options) => new(options.BaseUrl ?? AdyenDefaults.BaseUrl);

    private static void SetHeaders(HttpClient http, AdyenOptions options)
    {
        http.DefaultRequestHeaders.Add("X-API-Key", options.ApiKey);
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    private static AdyenV71Provider Create(IServiceProvider sp, HttpClient http, AdyenOptions options)
        => new(new AdyenClientV71(http), options.MerchantAccount, options.Version, sp.GetRequiredService<IMapperFactory>());
}
