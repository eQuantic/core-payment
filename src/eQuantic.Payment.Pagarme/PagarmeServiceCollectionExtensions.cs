using System.Net.Http.Headers;
using System.Text;
using eQuantic.Mapper;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Models;
using eQuantic.Payment.Pagarme.V4;
using eQuantic.Payment.Pagarme.V5;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Payment.Pagarme;

public static class PagarmeServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Pagar.me provider. The concrete client (v4 or v5) is selected by
    /// <see cref="PagarmeOptions.Version"/>, so callers depend only on the unified <c>IPaymentProvider</c>.
    /// </summary>
    public static PaymentBuilder AddPagarme(this PaymentBuilder builder, Action<PagarmeOptions> configure, bool asDefault = false)
    {
        var options = new PagarmeOptions { ApiKey = string.Empty };
        configure(options);

        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new ArgumentException("PagarmeOptions.ApiKey is required.", nameof(configure));
        }

        // Register this assembly's eQuantic.Mapper mappers (idempotent for the factory itself).
        builder.Services.AddMappers(o => o.FromAssembly(typeof(PagarmeServiceCollectionExtensions).Assembly));

        var name = HttpClientName(options.Version);
        builder.Services.AddHttpClient(name, http =>
        {
            http.BaseAddress = BaseAddress(options);
            SetHeaders(http, options);
        });

        var info = new ProviderInfo(PagarmeDefaults.ProviderName, PagarmeDefaults.VersionString(options.Version));
        return builder.AddProvider(
            info,
            sp => Create(sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(name), options),
            asDefault);
    }

    /// <summary>
    /// Registers the Pagar.me provider with the options in the application's configuration, under
    /// <c>eQuanticPayment:Pagarme</c>, or under <c>Pagarme</c> in the section given to <c>AddPayments</c>:
    /// <c>ApiKey</c>, <c>Version</c> (<c>v5</c>, the default, or <c>v4</c>) and <c>BaseUrl</c>.
    /// <para>
    /// They are read when the host starts. With no <c>ApiKey</c>, the provider is left out. A setting that is missing,
    /// misspelt or cannot be used stops the start. A list registers one version for each of its items.
    /// </para>
    /// </summary>
    public static PaymentBuilder AddPagarme(this PaymentBuilder builder)
    {
        builder.Services.AddMappers(o => o.FromAssembly(typeof(PagarmeServiceCollectionExtensions).Assembly));
        builder.Services.AddHttpClient(PagarmeDefaults.V5HttpClientName);
        builder.Services.AddHttpClient(PagarmeDefaults.V4HttpClientName);

        return builder.AddConfiguredProvider(
            PagarmeDefaults.ProviderName,
            "Pagarme",
            Enum.GetValues<PagarmeApiVersion>().Select(PagarmeDefaults.VersionString),
            Read,
            options => PagarmeDefaults.VersionString(options.Version),
            (sp, options) =>
            {
                var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName(options.Version));
                http.BaseAddress ??= BaseAddress(options);
                SetHeaders(http, options);
                return Create(sp, http, options);
            });
    }

    private static PagarmeOptions Read(ProviderSettings settings)
    {
        var options = new PagarmeOptions { ApiKey = settings.Credential(nameof(PagarmeOptions.ApiKey)) };
        options.Version = settings.Version(PagarmeDefaults.VersionString, options.Version);
        options.BaseUrl = settings.Address(nameof(PagarmeOptions.BaseUrl));
        return options;
    }

    private static string HttpClientName(PagarmeApiVersion version) => version switch
    {
        PagarmeApiVersion.V5 => PagarmeDefaults.V5HttpClientName,
        PagarmeApiVersion.V4 => PagarmeDefaults.V4HttpClientName,
        _ => throw new ArgumentOutOfRangeException(nameof(version), version, "Unsupported Pagar.me version."),
    };

    private static Uri BaseAddress(PagarmeOptions options)
        => new(options.BaseUrl ?? (options.Version == PagarmeApiVersion.V5 ? PagarmeDefaults.V5BaseUrl : PagarmeDefaults.V4BaseUrl));

    private static void SetHeaders(HttpClient http, PagarmeOptions options)
    {
        if (options.Version == PagarmeApiVersion.V5)
        {
            var basicAuth = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.ApiKey}:"));
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basicAuth);
        }

        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    private static IPaymentProvider Create(IServiceProvider sp, HttpClient http, PagarmeOptions options)
    {
        var mappers = sp.GetRequiredService<IMapperFactory>();
        return options.Version == PagarmeApiVersion.V5
            ? new PagarmeProviderV5(new PagarmeClientV5(http), mappers)
            : new PagarmeProviderV4(new PagarmeClientV4(http, options.ApiKey), mappers);
    }
}
