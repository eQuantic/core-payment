using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using Microsoft.Extensions.Configuration;

namespace eQuantic.Payment.DependencyInjection;

/// <summary>
/// Tracks which provider/version pairs the code registered with their options, and which one is the default. The
/// gateways registered with no options are known only once the configuration is read, so the ones an application has are
/// <see cref="IPaymentProviderFactory.GetRegistered"/>'s.
/// </summary>
public sealed class PaymentRegistry
{
    private readonly List<ProviderInfo> _providers = [];
    private readonly List<Registration> _registrations = [];

    /// <summary>
    /// The default the code registered: the provider added with <c>asDefault: true</c>, or the first one. A default
    /// named in the configuration wins over it, so the one in effect is <see cref="IPaymentProviderFactory.GetDefault"/>'s.
    /// </summary>
    public string? DefaultKey { get; private set; }

    public IReadOnlyCollection<ProviderInfo> Providers => _providers;

    /// <summary>The section of the configuration the registration gave, read instead of the application's own.</summary>
    internal IConfigurationSection? Settings { get; set; }

    /// <summary>Every registration, in the order of the calls: with its options in code, or in the configuration.</summary>
    internal IReadOnlyList<Registration> Registrations => _registrations;

    /// <summary>The provider added with <c>asDefault: true</c>, the last one when several are.</summary>
    internal string? MarkedKey { get; private set; }

    internal void Register(ProviderInfo info, bool asDefault)
    {
        _registrations.Add(new Registration(info, null));
        _providers.RemoveAll(p => p.Key == info.Key);
        _providers.Add(info);

        if (asDefault)
        {
            MarkedKey = info.Key;
        }

        if (asDefault || DefaultKey is null)
        {
            DefaultKey = info.Key;
        }
    }

    /// <summary>Registers a gateway whose options the configuration gives. A second one with its name replaces it.</summary>
    internal void Register(ConfiguredProvider gateway)
    {
        var registration = new Registration(null, gateway);
        var index = _registrations.FindIndex(r => string.Equals(r.Configured?.Name, gateway.Name, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            _registrations.Add(registration);
        }
        else
        {
            _registrations[index] = registration;
        }
    }

    internal readonly record struct Registration(ProviderInfo? InCode, ConfiguredProvider? Configured);
}
