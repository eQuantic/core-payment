using System.Net.Http.Headers;
using eQuantic.Mapper;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Models;
using eQuantic.Payment.PagSeguro.Orders;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Payment.PagSeguro;

public static class PagSeguroServiceCollectionExtensions
{
    /// <summary>
    /// Registers the PagSeguro / PagBank provider (modern Orders/Charges API), so callers depend only on
    /// the unified <c>IPaymentProvider</c>.
    /// </summary>
    public static PaymentBuilder AddPagSeguro(this PaymentBuilder builder, Action<PagSeguroOptions> configure, bool asDefault = false)
    {
        var options = new PagSeguroOptions { Token = string.Empty };
        configure(options);

        if (string.IsNullOrWhiteSpace(options.Token))
        {
            throw new ArgumentException("PagSeguroOptions.Token is required.", nameof(configure));
        }

        builder.Services.AddMappers(o => o.FromAssembly(typeof(PagSeguroServiceCollectionExtensions).Assembly));

        builder.Services.AddHttpClient(PagSeguroDefaults.OrdersHttpClientName, http =>
        {
            http.BaseAddress = BaseAddress(options);
            SetHeaders(http, options);
        });

        var info = new ProviderInfo(PagSeguroDefaults.ProviderName, PagSeguroDefaults.VersionString(PagSeguroApiVersion.Orders));
        return builder.AddProvider(
            info,
            sp => Create(sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(PagSeguroDefaults.OrdersHttpClientName)),
            asDefault);
    }

    /// <summary>
    /// Registers the PagSeguro / PagBank provider with the options in the application's configuration, under
    /// <c>eQuanticPayment:PagSeguro</c>, or under <c>PagSeguro</c> in the section given to <c>AddPayments</c>:
    /// <c>Token</c>, <c>Version</c> (<c>orders</c>, the only one) and <c>BaseUrl</c>.
    /// <para>
    /// They are read when the host starts. With no <c>Token</c>, the provider is left out. A setting that is missing,
    /// misspelt or cannot be used stops the start.
    /// </para>
    /// </summary>
    public static PaymentBuilder AddPagSeguro(this PaymentBuilder builder)
    {
        builder.Services.AddMappers(o => o.FromAssembly(typeof(PagSeguroServiceCollectionExtensions).Assembly));
        builder.Services.AddHttpClient(PagSeguroDefaults.OrdersHttpClientName);

        return builder.AddConfiguredProvider(
            PagSeguroDefaults.ProviderName,
            "PagSeguro",
            Enum.GetValues<PagSeguroApiVersion>().Select(PagSeguroDefaults.VersionString),
            Read,
            options => PagSeguroDefaults.VersionString(options.Version),
            (sp, options) =>
            {
                var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(PagSeguroDefaults.OrdersHttpClientName);
                http.BaseAddress ??= BaseAddress(options);
                SetHeaders(http, options);
                return Create(sp, http);
            });
    }

    private static PagSeguroOptions Read(ProviderSettings settings)
    {
        var options = new PagSeguroOptions { Token = settings.Credential(nameof(PagSeguroOptions.Token)) };
        options.Version = settings.Version(PagSeguroDefaults.VersionString, options.Version);
        options.BaseUrl = settings.Address(nameof(PagSeguroOptions.BaseUrl));
        return options;
    }

    private static Uri BaseAddress(PagSeguroOptions options) => new(options.BaseUrl ?? PagSeguroDefaults.BaseUrl);

    private static void SetHeaders(HttpClient http, PagSeguroOptions options)
    {
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.Token);
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    private static PagSeguroOrdersProvider Create(IServiceProvider sp, HttpClient http)
        => new(new PagSeguroOrdersClient(http), sp.GetRequiredService<IMapperFactory>());
}
