using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.DependencyInjection;

/// <summary>
/// Reads the settings from the section the registration gave or, with none, from the application's own
/// <c>eQuanticPayment</c>, and refuses a gateway's settings that cannot be used and a default nobody registered. Both
/// happen when the settings are first asked for, which a host does as it starts, so every gateway is registered by then.
/// </summary>
internal sealed class PaymentSettingsSetup(PaymentRegistry registry, IServiceProvider services)
    : IConfigureOptions<PaymentSettings>, IValidateOptions<PaymentSettings>
{
    // The host's start and the factory each ask for the settings, and the gateways' are read, and warned of, once.
    private readonly Lazy<PaymentGateways> _gateways = new(() => new PaymentGateways(
        registry,
        SectionOf(registry, services),
        services.GetService<ILoggerFactory>()?.CreateLogger("eQuantic.Payment") ?? NullLogger.Instance));

    public void Configure(PaymentSettings options)
    {
        options.Gateways = _gateways.Value;
        if (SectionOf(registry, services) is not { } section)
        {
            return;
        }

        var setting = section.GetSection(nameof(PaymentSettings.Default));
        options.DefaultPath = setting.Path;

        // A variable a deployment leaves empty is no choice, as a blank field of a request is one not given.
        options.Default = string.IsNullOrWhiteSpace(setting.Value) ? null : setting.Value.Trim();
    }

    public ValidateOptionsResult Validate(string? name, PaymentSettings options)
    {
        var gateways = options.Gateways;
        string[] errors = options.Default is null || gateways.Find(options.Default) is not null || gateways.IsRefused(options.Default)
            ? [.. gateways.Errors]
            : [.. gateways.Errors, NotRegistered(options, options.Default)];
        return errors.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static string NotRegistered(PaymentSettings options, string value)
    {
        // The value stays out of the message, which ends up in a log: it may be a key pasted in the wrong setting.
        var registered = options.Gateways.Providers.Count == 0
            ? "No gateway is registered."
            : $"Registered: {string.Join(", ", options.Gateways.Providers.Select(provider => provider.Key))}.";
        return $"The default payment gateway that '{options.DefaultPath}' names is not registered. {registered}{options.Gateways.LeftOut(value)} " +
            "Set it to one of them, as 'name' or 'name@version', or remove it to keep the default the code registers.";
    }

    private static IConfigurationSection? SectionOf(PaymentRegistry registry, IServiceProvider services)
        => registry.Settings ?? services.GetService<IConfiguration>()?.GetSection(PaymentSettings.SectionName);
}
