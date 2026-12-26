using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Exceptions;
using eQuantic.Payment.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace eQuantic.Payment.DependencyInjection;

/// <summary>
/// The gateways one application has: the ones whose options its code gives and, of the ones registered with no options,
/// those its configuration has credentials for. It is read once for each container, since two of them may be built from
/// the same registrations with different configurations.
/// </summary>
internal sealed class PaymentGateways
{
    private readonly List<ProviderInfo> _providers = [];
    private readonly Dictionary<string, ConfiguredVersion> _configured = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Name, string Path)> _leftOut = [];
    private readonly HashSet<string> _refused = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _errors = [];
    private readonly bool _hasConfiguration;

    public PaymentGateways(PaymentRegistry registry, IConfigurationSection? settings, ILogger logger)
    {
        _hasConfiguration = settings is not null;
        var inCode = registry.Providers.Select(provider => provider.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var registration in registry.Registrations)
        {
            if (registration.InCode is { } info)
            {
                Add(info);
            }
            else if (registration.Configured is { } gateway)
            {
                Read(gateway, settings, inCode, logger);
            }
        }

        DefaultKey = registry.MarkedKey ?? DefaultKey;
        if (settings is not null)
        {
            WarnOfSectionsNotRead(registry, settings, logger);
        }
    }

    /// <summary>Every gateway registered, in the order of the registrations.</summary>
    public IReadOnlyCollection<ProviderInfo> Providers => _providers;

    /// <summary>The default when the configuration names none: the one the code marked, or the first one registered.</summary>
    public string? DefaultKey { get; private set; }

    /// <summary>What is wrong with the gateways' settings.</summary>
    public IReadOnlyList<string> Errors => _errors;

    /// <summary>Latest registered version for a provider name, or <c>null</c>.</summary>
    public ProviderInfo? FindByName(string name)
        => _providers.LastOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The provider a setting names, as <c>name</c> or <c>name@version</c>, or <c>null</c>.</summary>
    public ProviderInfo? Find(string nameOrKey)
        => FindByName(nameOrKey)
            ?? _providers.FirstOrDefault(p => string.Equals(p.Key, nameOrKey, StringComparison.OrdinalIgnoreCase));

    public ProviderInfo? FindByKey(string name, string version)
        => _providers.FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.Version, version, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the gateway a setting names has an error of its own, which already says why it is not there.</summary>
    public bool IsRefused(string nameOrKey) => _refused.Contains(NameOf(nameOrKey));

    /// <summary>
    /// Why gateways the code registers are not there, or an empty text when none was left out: all of them, or only the
    /// one a setting names.
    /// </summary>
    public string LeftOut(string? nameOrKey = null)
    {
        var name = nameOrKey is null ? null : NameOf(nameOrKey);
        var leftOut = _leftOut
            .Where(gateway => name is null || string.Equals(gateway.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(gateway => $" {gateway.Name} was left out: '{gateway.Path}' has no credentials.")
            .ToArray();
        return leftOut.Length == 0 || _hasConfiguration
            ? string.Concat(leftOut)
            : string.Concat(leftOut) + " There is no IConfiguration among the services: add it, or give AddPayments the section with the settings.";
    }

    /// <summary>Creates a gateway with the options the configuration gave it.</summary>
    public IPaymentProvider Create(string key, IServiceProvider services)
        => _configured.TryGetValue(key, out var gateway)
            ? gateway.Create(services)
            : throw new ProviderNotRegisteredException(key);

    private static string NameOf(string nameOrKey) => nameOrKey.Split('@', 2)[0];

    private void Add(ProviderInfo info)
    {
        _providers.RemoveAll(p => p.Key == info.Key);
        _providers.Add(info);
        DefaultKey ??= info.Key;
    }

    private void Read(ConfiguredProvider gateway, IConfigurationSection? settings, HashSet<string> inCode, ILogger logger)
    {
        if (settings is null)
        {
            _leftOut.Add((gateway.Name, ConfigurationPath.Combine(PaymentSettings.SectionName, gateway.Section)));
            return;
        }

        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in Versions(gateway, settings.GetSection(gateway.Section)))
        {
            var options = new ProviderSettings(section);
            var version = gateway.Read(options);
            var errors = options.Errors();
            if (options.HasCredentials && options.HasVersion && !paths.TryAdd(version.Version, section.Path))
            {
                errors = [.. errors, $"'{paths[version.Version]}' and '{section.Path}' are the same version of {gateway.Name}. Give each one its own 'Version'."];
            }

            if (errors.Count > 0)
            {
                Refuse(gateway, errors);
            }
            else if (!options.HasCredentials)
            {
                _leftOut.Add((gateway.Name, section.Path));
            }
            else
            {
                Add(gateway, version, section.Path, inCode, logger);
            }
        }
    }

    /// <summary>The sections with a version's settings: the gateway's own or, when it is a list, each of its items.</summary>
    private IReadOnlyList<IConfigurationSection> Versions(ConfiguredProvider gateway, IConfigurationSection section)
    {
        var settings = section.GetChildren().Where(ProviderSettings.IsGiven).ToArray();
        var items = settings.Where(setting => setting.Key.Length > 0 && setting.Key.All(char.IsAsciiDigit)).ToArray();
        if (items.Length == 0 || !string.IsNullOrWhiteSpace(section.Value))
        {
            return [section];
        }

        if (items.Length < settings.Length)
        {
            var other = settings.First(setting => !items.Contains(setting));
            Refuse(gateway, [$"'{section.Path}' takes the settings of one version or a list of versions, and has both: '{items[0].Path}' and '{other.Path}'."]);
            return [];
        }

        return items;
    }

    private void Add(ConfiguredProvider gateway, ConfiguredVersion version, string path, HashSet<string> inCode, ILogger logger)
    {
        var info = new ProviderInfo(gateway.Name, version.Version);
        if (inCode.Contains(info.Key))
        {
            logger.LogWarning(
                "The settings in '{Section}' are not used: the code gives the options of {Gateway} at that version, and the code wins.",
                path,
                gateway.Name);
            return;
        }

        Add(info);
        _configured[info.Key] = version;
    }

    private void Refuse(ConfiguredProvider gateway, IEnumerable<string> errors)
    {
        _refused.Add(gateway.Name);
        _errors.AddRange(errors);
    }

    private static void WarnOfSectionsNotRead(PaymentRegistry registry, IConfigurationSection settings, ILogger logger)
    {
        var configured = registry.Registrations.Select(registration => registration.Configured?.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sections = settings.GetChildren().Where(ProviderSettings.IsGiven).ToArray();
        foreach (var name in registry.Providers.Select(provider => provider.Name).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!configured.Contains(name)
                && sections.FirstOrDefault(section => string.Equals(section.Key, name, StringComparison.OrdinalIgnoreCase)) is { } section)
            {
                logger.LogWarning(
                    "The settings in '{Section}' are not used: the code gives the options of {Gateway}, and the code wins. To take them from the configuration, register it with no options.",
                    section.Path,
                    name);
            }
        }
    }
}
