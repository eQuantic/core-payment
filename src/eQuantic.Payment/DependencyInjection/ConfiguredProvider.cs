using eQuantic.Payment.Abstractions;

namespace eQuantic.Payment.DependencyInjection;

/// <summary>A gateway the code registered with no options, which the configuration gives.</summary>
/// <param name="Name">The gateway's name, <c>stripe</c>.</param>
/// <param name="Section">Its section's, <c>Stripe</c>.</param>
/// <param name="Read">Reads one section of settings, which is one version of the gateway.</param>
internal sealed record ConfiguredProvider(
    string Name,
    string Section,
    Func<ProviderSettings, ConfiguredVersion> Read);

/// <summary>One version of a gateway, with the options the configuration gave it.</summary>
/// <param name="Version">The version, as the answers name it.</param>
/// <param name="Create">Creates the provider with those options.</param>
internal sealed record ConfiguredVersion(string Version, Func<IServiceProvider, IPaymentProvider> Create);
