using System.Net.Http.Headers;
using eQuantic.Mapper;
using eQuantic.Payment.Asaas.V3;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Models;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Payment.Asaas;

public static class AsaasServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Asaas provider (API v3), so callers depend only on the unified <c>IPaymentProvider</c>.
    /// Authentication uses the custom <c>access_token</c> header (not <c>Bearer</c>) plus a mandatory
    /// <c>User-Agent</c> header.
    /// </summary>
    public static PaymentBuilder AddAsaas(this PaymentBuilder builder, Action<AsaasOptions> configure, bool asDefault = false)
    {
        var options = new AsaasOptions { ApiKey = string.Empty };
        configure(options);

        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new ArgumentException("AsaasOptions.ApiKey is required.", nameof(configure));
        }

        if (options.Version != AsaasApiVersion.V3)
        {
            throw new ArgumentOutOfRangeException(nameof(configure), options.Version, "Unsupported Asaas version.");
        }

        builder.Services.AddMappers(o => o.FromAssembly(typeof(AsaasServiceCollectionExtensions).Assembly));

        builder.Services.AddHttpClient(AsaasDefaults.HttpClientName, http =>
        {
            http.BaseAddress = BaseAddress(options);
            SetHeaders(http, options);
        });

        var info = new ProviderInfo(AsaasDefaults.ProviderName, AsaasDefaults.VersionString(AsaasApiVersion.V3));
        return builder.AddProvider(
            info,
            sp => Create(sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(AsaasDefaults.HttpClientName)),
            asDefault);
    }

    /// <summary>
    /// Registers the Asaas provider with the options in the application's configuration, under
    /// <c>eQuanticPayment:Asaas</c>, or under <c>Asaas</c> in the section given to <c>AddPayments</c>:
    /// <c>ApiKey</c>, <c>Version</c> (<c>v3</c>, the only one) and <c>BaseUrl</c>.
    /// <para>
    /// They are read when the host starts. With no <c>ApiKey</c>, the provider is left out. A setting that is missing,
    /// misspelt or cannot be used stops the start.
    /// </para>
    /// </summary>
    public static PaymentBuilder AddAsaas(this PaymentBuilder builder)
    {
        builder.Services.AddMappers(o => o.FromAssembly(typeof(AsaasServiceCollectionExtensions).Assembly));
        builder.Services.AddHttpClient(AsaasDefaults.HttpClientName);

        return builder.AddConfiguredProvider(
            AsaasDefaults.ProviderName,
            "Asaas",
            Enum.GetValues<AsaasApiVersion>().Select(AsaasDefaults.VersionString),
            Read,
            options => AsaasDefaults.VersionString(options.Version),
            (sp, options) =>
            {
                var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(AsaasDefaults.HttpClientName);
                http.BaseAddress ??= BaseAddress(options);
                SetHeaders(http, options);
                return Create(sp, http);
            });
    }

    private static AsaasOptions Read(ProviderSettings settings)
    {
        var options = new AsaasOptions { ApiKey = settings.Credential(nameof(AsaasOptions.ApiKey)) };
        options.Version = settings.Version(AsaasDefaults.VersionString, options.Version);
        options.BaseUrl = settings.Address(nameof(AsaasOptions.BaseUrl));
        return options;
    }

    private static Uri BaseAddress(AsaasOptions options) => new(options.BaseUrl ?? AsaasDefaults.BaseUrl);

    private static void SetHeaders(HttpClient http, AsaasOptions options)
    {
        http.DefaultRequestHeaders.TryAddWithoutValidation("access_token", options.ApiKey);
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AsaasDefaults.UserAgent);
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    private static AsaasV3Provider Create(IServiceProvider sp, HttpClient http)
        => new(new AsaasV3Client(http), sp.GetRequiredService<IMapperFactory>());
}
