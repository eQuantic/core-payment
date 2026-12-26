using eQuantic.Payment.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the unified payment infrastructure. Provider packages plug into the builder:
    /// <code>
    /// services.AddPayments(payments => payments
    ///     .AddPagarme()
    ///     .AddStripe());
    /// </code>
    /// The application's configuration gives each gateway its options, credentials included, in the section with its name:
    /// <c>eQuanticPayment:Stripe:ApiKey</c>, or <c>eQuanticPayment__Stripe__ApiKey</c> in the environment. A gateway with
    /// no credentials there is left out. The options can be given in code instead, <c>AddStripe(o => ...)</c>, and win over
    /// that section.
    /// <para>
    /// <c>eQuanticPayment:Default</c> names the default gateway, by its name or as <c>name@version</c>, and wins over
    /// <c>asDefault</c>. The settings are read once, when the host starts, and one that is missing, misspelt or cannot be
    /// used stops the start, as a default that is not registered does.
    /// </para>
    /// </summary>
    public static IServiceCollection AddPayments(this IServiceCollection services, Action<PaymentBuilder> configure)
    {
        var registry = GetOrCreateRegistry(services);
        var builder = new PaymentBuilder(services, registry);
        configure(builder);

        services.TryAddSingleton<IPaymentProviderFactory, PaymentProviderFactory>();
        return services;
    }

    /// <summary>
    /// Registers the unified payment infrastructure, as <see cref="AddPayments(IServiceCollection, Action{PaymentBuilder})"/>
    /// does, with the settings of <paramref name="settings"/> instead of the <c>eQuanticPayment</c> section: for an
    /// application that keeps them under another name, or has no <see cref="IConfiguration"/> in its container.
    /// <code>
    /// services.AddPayments(configuration.GetSection("Checkout:Gateways"), payments => payments
    ///     .AddPagarme()
    ///     .AddStripe());
    /// </code>
    /// </summary>
    /// <param name="services">The application's services.</param>
    /// <param name="settings">The section with the <c>Default</c> gateway's name and each gateway's own section.</param>
    /// <param name="configure">Adds the gateways.</param>
    public static IServiceCollection AddPayments(
        this IServiceCollection services,
        IConfigurationSection settings,
        Action<PaymentBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(settings);

        GetOrCreateRegistry(services).Settings = settings;
        return services.AddPayments(configure);
    }

    private static PaymentRegistry GetOrCreateRegistry(IServiceCollection services)
    {
        var existing = services
            .FirstOrDefault(d => d.ServiceType == typeof(PaymentRegistry))?
            .ImplementationInstance as PaymentRegistry;

        if (existing is not null)
        {
            return existing;
        }

        var registry = new PaymentRegistry();
        services.AddSingleton(registry);
        services.AddSingleton<PaymentSettingsSetup>();
        services.AddSingleton<IConfigureOptions<PaymentSettings>>(sp => sp.GetRequiredService<PaymentSettingsSetup>());
        services.AddSingleton<IValidateOptions<PaymentSettings>>(sp => sp.GetRequiredService<PaymentSettingsSetup>());
        services.AddOptions<PaymentSettings>().ValidateOnStart();
        return registry;
    }
}
