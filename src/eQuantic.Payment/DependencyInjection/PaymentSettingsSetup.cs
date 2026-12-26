using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.DependencyInjection;

/// <summary>
/// Reads the settings from the section the registration gave or, with none, from the application's own
/// <c>eQuanticPayment</c>, and refuses a default nobody registered. Both happen when the settings are first asked for,
/// which a host does as it starts, so every gateway is registered by then.
/// </summary>
internal sealed class PaymentSettingsSetup(PaymentRegistry registry, IServiceProvider services)
    : IConfigureOptions<PaymentSettings>, IValidateOptions<PaymentSettings>
{
    public void Configure(PaymentSettings options)
    {
        var section = registry.Settings
            ?? services.GetService<IConfiguration>()?.GetSection(PaymentSettings.SectionName);
        if (section is null)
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
        if (options.Default is null || registry.Find(options.Default) is not null)
        {
            return ValidateOptionsResult.Success;
        }

        // The value stays out of the message, which ends up in a log: it may be a key pasted in the wrong setting.
        var registered = registry.Providers.Count == 0
            ? "No gateway is registered."
            : $"Registered: {string.Join(", ", registry.Providers.Select(provider => provider.Key))}.";
        return ValidateOptionsResult.Fail(
            $"The default payment gateway that '{options.DefaultPath}' names is not registered. {registered} " +
            "Set it to one of them, as 'name' or 'name@version', or remove it to keep the default the code registers.");
    }
}
