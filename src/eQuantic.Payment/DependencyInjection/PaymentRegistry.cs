using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using Microsoft.Extensions.Configuration;

namespace eQuantic.Payment.DependencyInjection;

/// <summary>Tracks which provider/version pairs were registered and which one is the default.</summary>
public sealed class PaymentRegistry
{
    private readonly List<ProviderInfo> _providers = [];

    /// <summary>
    /// The default the code registered: the provider added with <c>asDefault: true</c>, or the first one. A default
    /// named in the configuration wins over it, so the one in effect is <see cref="IPaymentProviderFactory.GetDefault"/>'s.
    /// </summary>
    public string? DefaultKey { get; private set; }

    public IReadOnlyCollection<ProviderInfo> Providers => _providers;

    /// <summary>The section of the configuration the registration gave, read instead of the application's own.</summary>
    internal IConfigurationSection? Settings { get; set; }

    internal void Register(ProviderInfo info, bool asDefault)
    {
        _providers.RemoveAll(p => p.Key == info.Key);
        _providers.Add(info);

        if (asDefault || DefaultKey is null)
        {
            DefaultKey = info.Key;
        }
    }

    /// <summary>Latest registered version for a provider name, or <c>null</c>.</summary>
    internal ProviderInfo? FindByName(string name)
        => _providers.LastOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The provider a setting names, as <c>name</c> or <c>name@version</c>, or <c>null</c>.</summary>
    internal ProviderInfo? Find(string nameOrKey)
        => FindByName(nameOrKey)
            ?? _providers.FirstOrDefault(p => string.Equals(p.Key, nameOrKey, StringComparison.OrdinalIgnoreCase));

    internal ProviderInfo? FindByKey(string name, string version)
        => _providers.FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.Version, version, StringComparison.OrdinalIgnoreCase));
}
