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
    ///     .AddPagarme(o => { o.ApiKey = "sk_..."; o.Version = PagarmeApiVersion.V5; }, asDefault: true)
    ///     .AddStripe(o => { o.ApiKey = "sk_..."; }));
    /// </code>
    /// The application's configuration can name the default gateway, by its name or as <c>name@version</c>, and wins
    /// over <c>asDefault</c>: <c>eQuanticPayment:Default</c>, or <c>eQuanticPayment__Default</c> in the environment.
    /// It is read once, when the host starts, and a gateway that is not registered stops the start.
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
    ///     .AddPagarme(o => { o.ApiKey = "sk_..."; })
    ///     .AddStripe(o => { o.ApiKey = "sk_..."; }));
    /// </code>
    /// </summary>
    /// <param name="services">The application's services.</param>
    /// <param name="settings">The section whose <c>Default</c> names the default gateway.</param>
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
