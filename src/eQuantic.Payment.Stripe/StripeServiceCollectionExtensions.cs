using System.Net.Http.Headers;
using eQuantic.Mapper;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Models;
using eQuantic.Payment.Stripe.V1;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Payment.Stripe;

public static class StripeServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Stripe provider. The pinned <c>Stripe-Version</c> is taken from
    /// <see cref="StripeOptions.Version"/> and surfaced in the unified <c>ProviderInfo</c>.
    /// </summary>
    public static PaymentBuilder AddStripe(this PaymentBuilder builder, Action<StripeOptions> configure, bool asDefault = false)
    {
        var options = new StripeOptions { ApiKey = string.Empty };
        configure(options);

        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new ArgumentException("StripeOptions.ApiKey is required.", nameof(configure));
        }

        // Register this assembly's eQuantic.Mapper mappers (idempotent for the factory itself).
        builder.Services.AddMappers(o => o.FromAssembly(typeof(StripeServiceCollectionExtensions).Assembly));

        // Every registration shares this client's name, and configuring it here would add up: two versions registered
        // side by side would each send both versions, and the key registered last. Each provider sets its own below.
        builder.Services.AddHttpClient(StripeDefaults.HttpClientName);

        var info = new ProviderInfo(StripeDefaults.ProviderName, StripeDefaults.VersionString(options.Version));
        return builder.AddProvider(info, sp => Create(sp, options), asDefault);
    }

    /// <summary>
    /// Registers the Stripe provider with the options in the application's configuration, under
    /// <c>eQuanticPayment:Stripe</c>, or under <c>Stripe</c> in the section given to <c>AddPayments</c>:
    /// <c>ApiKey</c>, <c>Version</c> (as the answers name it, <c>2026-12-16.endive</c>), <c>BaseUrl</c>,
    /// <c>WebhookSecret</c> and <c>WebhookTolerance</c> (<c>hh:mm:ss</c>).
    /// <para>
    /// They are read when the host starts. With no <c>ApiKey</c> nor <c>WebhookSecret</c>, the provider is left out. A setting that is missing,
    /// misspelt or cannot be used stops the start. A list registers one version for each of its items.
    /// </para>
    /// </summary>
    public static PaymentBuilder AddStripe(this PaymentBuilder builder)
    {
        builder.Services.AddMappers(o => o.FromAssembly(typeof(StripeServiceCollectionExtensions).Assembly));
        builder.Services.AddHttpClient(StripeDefaults.HttpClientName);

        return builder.AddConfiguredProvider(
            StripeDefaults.ProviderName,
            "Stripe",
            Enum.GetValues<StripeApiVersion>().Select(StripeDefaults.VersionString),
            Read,
            options => StripeDefaults.VersionString(options.Version),
            Create);
    }

    private static StripeOptions Read(ProviderSettings settings)
    {
        var options = new StripeOptions { ApiKey = settings.Credential(nameof(StripeOptions.ApiKey)) };
        options.Version = settings.Version(StripeDefaults.VersionString, options.Version);
        options.BaseUrl = settings.Address(nameof(StripeOptions.BaseUrl));
        options.WebhookSecret = settings.OptionalCredential(nameof(StripeOptions.WebhookSecret));
        options.WebhookTolerance = settings.Duration(nameof(StripeOptions.WebhookTolerance), options.WebhookTolerance);
        return options;
    }

    private static StripeProviderV1 Create(IServiceProvider sp, StripeOptions options)
    {
        var httpFactory = sp.GetRequiredService<IHttpClientFactory>();
        var mappers = sp.GetRequiredService<IMapperFactory>();
        var http = httpFactory.CreateClient(StripeDefaults.HttpClientName);
        http.BaseAddress ??= new Uri(options.BaseUrl ?? StripeDefaults.BaseUrl);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        http.DefaultRequestHeaders.Add("Stripe-Version", StripeDefaults.StripeVersionHeader(options.Version));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        var client = new StripeClientV1(http);
        var clock = sp.GetService<TimeProvider>() ?? TimeProvider.System;
        return new StripeProviderV1(client, options.Version, mappers, options.WebhookSecret, options.WebhookTolerance, clock);
    }
}
