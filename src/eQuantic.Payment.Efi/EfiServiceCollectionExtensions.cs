using System.Net.Http.Headers;
using eQuantic.Mapper;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Efi.Cobrancas;
using eQuantic.Payment.Efi.Pix;
using eQuantic.Payment.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace eQuantic.Payment.Efi;

public static class EfiServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Efí provider. The product (<see cref="EfiApiVersion.Pix"/> or
    /// <see cref="EfiApiVersion.Cobrancas"/>) is selected by <see cref="EfiOptions.Version"/>. The Pix API
    /// requires <see cref="EfiOptions.Certificate"/> (mTLS), attached to the HTTP handler.
    /// </summary>
    public static PaymentBuilder AddEfi(this PaymentBuilder builder, Action<EfiOptions> configure, bool asDefault = false)
    {
        var options = new EfiOptions { ClientId = string.Empty, ClientSecret = string.Empty };
        configure(options);

        if (string.IsNullOrWhiteSpace(options.ClientId) || string.IsNullOrWhiteSpace(options.ClientSecret))
        {
            throw new ArgumentException("EfiOptions.ClientId and ClientSecret are required.", nameof(configure));
        }

        builder.Services.AddMappers(o => o.FromAssembly(typeof(EfiServiceCollectionExtensions).Assembly));

        return options.Version switch
        {
            EfiApiVersion.Pix => AddPix(builder, options, asDefault),
            EfiApiVersion.Cobrancas => AddCobrancas(builder, options, asDefault),
            _ => throw new ArgumentOutOfRangeException(nameof(configure), options.Version, "Unsupported Efí version."),
        };
    }

    /// <summary>
    /// Registers the Efí provider with the options in the application's configuration, under
    /// <c>eQuanticPayment:Efi</c>, or under <c>Efi</c> in the section given to <c>AddPayments</c>: <c>ClientId</c>,
    /// <c>ClientSecret</c>, <c>Version</c> (<c>pix</c>, the default, or <c>cobrancas</c>), <c>Sandbox</c>, <c>BaseUrl</c>
    /// and, for the Pix API, <c>PixKey</c> and <c>Certificate</c>, with its <c>Path</c> or its content as <c>Base64</c>,
    /// and its <c>Password</c> when it has one.
    /// <para>
    /// They are read when the host starts. With no <c>ClientId</c>, <c>ClientSecret</c> nor <c>Certificate</c>, the
    /// provider is left out. A setting that is missing, misspelt or cannot be used stops the start. A list registers one
    /// version for each of its items.
    /// </para>
    /// </summary>
    public static PaymentBuilder AddEfi(this PaymentBuilder builder)
    {
        builder.Services.AddMappers(o => o.FromAssembly(typeof(EfiServiceCollectionExtensions).Assembly));
        builder.Services.AddHttpClient(EfiDefaults.CobrancasTokenHttpClientName);
        builder.Services.AddHttpClient(EfiDefaults.CobrancasApiHttpClientName);
        builder.Services.TryAddSingleton<EfiPixCertificate>();
        foreach (var name in (string[])[EfiDefaults.PixTokenHttpClientName, EfiDefaults.PixApiHttpClientName])
        {
            builder.Services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(
                (handler, sp) => sp.GetRequiredService<EfiPixCertificate>().AttachTo(handler));
        }

        return builder.AddConfiguredProvider(
            EfiDefaults.ProviderName,
            "Efi",
            Enum.GetValues<EfiApiVersion>().Select(EfiDefaults.VersionString),
            Read,
            options => EfiDefaults.VersionString(options.Version),
            CreateConfigured);
    }

    private static EfiOptions Read(ProviderSettings settings)
    {
        var options = new EfiOptions
        {
            ClientId = settings.Credential(nameof(EfiOptions.ClientId)),
            ClientSecret = settings.Credential(nameof(EfiOptions.ClientSecret)),
        };
        options.Version = settings.Version(EfiDefaults.VersionString, options.Version);
        options.Sandbox = settings.Flag(nameof(EfiOptions.Sandbox), options.Sandbox);
        options.BaseUrl = settings.Address(nameof(EfiOptions.BaseUrl));

        // A version that was refused may have been meant as either, so nothing is said to be missing for it.
        if (options.Version == EfiApiVersion.Pix && !settings.IsRefused(nameof(EfiOptions.Version)))
        {
            options.Certificate = EfiCertificate.Read(settings);
            options.PixKey = settings.Required(nameof(EfiOptions.PixKey));
        }
        else
        {
            EfiCertificate.Skip(settings);
            options.PixKey = settings.Text(nameof(EfiOptions.PixKey));
        }

        return options;
    }

    private static IPaymentProvider CreateConfigured(IServiceProvider sp, EfiOptions options)
    {
        var httpFactory = sp.GetRequiredService<IHttpClientFactory>();
        if (options.Version == EfiApiVersion.Cobrancas)
        {
            return CreateCobrancas(sp, options, Client(EfiDefaults.CobrancasTokenHttpClientName), Client(EfiDefaults.CobrancasApiHttpClientName));
        }

        // Before the clients, whose connections look for it.
        sp.GetRequiredService<EfiPixCertificate>().Value = options.Certificate;
        return CreatePix(sp, options, Client(EfiDefaults.PixTokenHttpClientName), Client(EfiDefaults.PixApiHttpClientName));

        HttpClient Client(string name)
        {
            var http = httpFactory.CreateClient(name);
            http.BaseAddress ??= new Uri(options.BaseUrl ?? EfiDefaults.BaseUrlFor(options.Version, options.Sandbox));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return http;
        }
    }

    private static EfiPixProvider CreatePix(IServiceProvider sp, EfiOptions options, HttpClient token, HttpClient api)
    {
        var tokenProvider = new EfiTokenProvider(token, options.ClientId, options.ClientSecret, EfiDefaults.PixTokenPath);
        return new EfiPixProvider(new EfiPixClient(api, tokenProvider), sp.GetRequiredService<IMapperFactory>(), options.PixKey);
    }

    private static EfiCobrancasProvider CreateCobrancas(IServiceProvider sp, EfiOptions options, HttpClient token, HttpClient api)
    {
        var tokenProvider = new EfiTokenProvider(token, options.ClientId, options.ClientSecret, EfiDefaults.CobrancasTokenPath);
        return new EfiCobrancasProvider(new EfiCobrancasClient(api, tokenProvider), sp.GetRequiredService<IMapperFactory>());
    }

    private static PaymentBuilder AddPix(PaymentBuilder builder, EfiOptions options, bool asDefault)
    {
        if (options.Certificate is null)
        {
            throw new ArgumentException("EfiOptions.Certificate (mTLS) is required for the Efí Pix API.", nameof(options));
        }

        var baseUrl = options.BaseUrl ?? EfiDefaults.BaseUrlFor(EfiApiVersion.Pix, options.Sandbox);
        var certificate = options.Certificate;

        ConfigureClientWithCertificate(builder, EfiDefaults.PixTokenHttpClientName, baseUrl, certificate);
        ConfigureClientWithCertificate(builder, EfiDefaults.PixApiHttpClientName, baseUrl, certificate);

        var info = new ProviderInfo(EfiDefaults.ProviderName, EfiDefaults.VersionString(EfiApiVersion.Pix));
        return builder.AddProvider(info, sp =>
        {
            var httpFactory = sp.GetRequiredService<IHttpClientFactory>();
            return CreatePix(sp, options, httpFactory.CreateClient(EfiDefaults.PixTokenHttpClientName), httpFactory.CreateClient(EfiDefaults.PixApiHttpClientName));
        }, asDefault);
    }

    private static PaymentBuilder AddCobrancas(PaymentBuilder builder, EfiOptions options, bool asDefault)
    {
        var baseUrl = options.BaseUrl ?? EfiDefaults.BaseUrlFor(EfiApiVersion.Cobrancas, options.Sandbox);

        ConfigureClient(builder, EfiDefaults.CobrancasTokenHttpClientName, baseUrl);
        ConfigureClient(builder, EfiDefaults.CobrancasApiHttpClientName, baseUrl);

        var info = new ProviderInfo(EfiDefaults.ProviderName, EfiDefaults.VersionString(EfiApiVersion.Cobrancas));
        return builder.AddProvider(info, sp =>
        {
            var httpFactory = sp.GetRequiredService<IHttpClientFactory>();
            return CreateCobrancas(sp, options, httpFactory.CreateClient(EfiDefaults.CobrancasTokenHttpClientName), httpFactory.CreateClient(EfiDefaults.CobrancasApiHttpClientName));
        }, asDefault);
    }

    private static void ConfigureClient(PaymentBuilder builder, string name, string baseUrl)
    {
        builder.Services.AddHttpClient(name, http =>
        {
            http.BaseAddress = new Uri(baseUrl);
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
    }

    private static void ConfigureClientWithCertificate(PaymentBuilder builder, string name, string baseUrl, System.Security.Cryptography.X509Certificates.X509Certificate2 certificate)
    {
        builder.Services.AddHttpClient(name, http =>
            {
                http.BaseAddress = new Uri(baseUrl);
                http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                var handler = new HttpClientHandler();
                handler.ClientCertificates.Add(certificate);
                return handler;
            });
    }
}
