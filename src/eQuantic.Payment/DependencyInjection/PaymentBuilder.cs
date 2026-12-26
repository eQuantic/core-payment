using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.DependencyInjection;

/// <summary>
/// Fluent builder used by provider packages (AddPagarme, AddStripe, ...) to register
/// their <see cref="IPaymentProvider"/> adapters as keyed services.
/// </summary>
public sealed class PaymentBuilder
{
    internal PaymentBuilder(IServiceCollection services, PaymentRegistry registry)
    {
        Services = services;
        Registry = registry;
    }

    public IServiceCollection Services { get; }

    public PaymentRegistry Registry { get; }

    /// <summary>
    /// Registers a provider adapter under <c>name@version</c>, with the options its code gives. Called by provider
    /// packages; call it directly only to plug in a custom provider.
    /// </summary>
    public PaymentBuilder AddProvider(
        ProviderInfo info,
        Func<IServiceProvider, IPaymentProvider> factory,
        bool asDefault = false)
    {
        Services.AddKeyedSingleton(NormalizeKey(info.Key), (sp, _) => factory(sp));
        Registry.Register(info, asDefault);
        return this;
    }

    /// <summary>
    /// Registers a gateway whose options the configuration gives, in <c>eQuanticPayment:{section}</c> or in the section
    /// given to <c>AddPayments</c>. Called by provider packages, for the registration that takes no options; call it
    /// directly only to plug in a custom provider.
    /// <para>
    /// The settings are read once, when the host starts. A gateway with none of its credentials there is left out, and
    /// one with a setting that is missing, unknown or cannot be used stops the start. A section that is a list
    /// registers one version for each of its items. A version that <see cref="AddProvider"/> registers too is that one's.
    /// </para>
    /// <code>
    /// payments.AddConfiguredProvider(
    ///     "acme", "Acme", ["v1"],
    ///     settings => new AcmeOptions { ApiKey = settings.Credential("ApiKey"), BaseUrl = settings.Address("BaseUrl") },
    ///     options => "v1",
    ///     (services, options) => new AcmeProvider(services.GetRequiredService&lt;IHttpClientFactory>(), options));
    /// </code>
    /// </summary>
    /// <param name="name">The gateway's name, as its answers have it.</param>
    /// <param name="section">The name of the gateway's section, as the errors write it.</param>
    /// <param name="versions">Every version the gateway can be registered at.</param>
    /// <param name="read">
    /// Reads the options from the settings. It reads every setting the gateway has, whatever the others say, and does not
    /// throw for one that is missing or wrong: the settings note it.
    /// </param>
    /// <param name="version">The version some options are for, one of <paramref name="versions"/>.</param>
    /// <param name="create">Creates the provider with its options.</param>
    public PaymentBuilder AddConfiguredProvider<TOptions>(
        string name,
        string section,
        IEnumerable<string> versions,
        Func<ProviderSettings, TOptions> read,
        Func<TOptions, string> version,
        Func<IServiceProvider, TOptions, IPaymentProvider> create)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(create);

        // Which of them the configuration has is not known yet, and the container takes no registration once it is.
        foreach (var key in versions.Select(each => new ProviderInfo(name, each).Key))
        {
            Services.TryAddKeyedSingleton(
                NormalizeKey(key),
                (services, _) => services.GetRequiredService<IOptions<PaymentSettings>>().Value.Gateways.Create(key, services));
        }

        Registry.Register(new ConfiguredProvider(name, section, settings =>
        {
            var options = read(settings);
            return new ConfiguredVersion(version(options), services => create(services, options));
        }));
        return this;
    }

    internal static string NormalizeKey(string key) => key.ToLowerInvariant();
}
