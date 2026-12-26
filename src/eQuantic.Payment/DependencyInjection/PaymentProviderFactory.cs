using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Exceptions;
using eQuantic.Payment.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.DependencyInjection;

internal sealed class PaymentProviderFactory(
    IServiceProvider serviceProvider,
    PaymentRegistry registry,
    IOptions<PaymentSettings> settings)
    : IPaymentProviderFactory
{
    // Read here, so a program with no host to check it at startup finds out when it first asks for the gateways.
    private readonly string? _configuredDefault = settings.Value.Default;

    public IPaymentProvider GetDefault()
    {
        var key = (_configuredDefault is null ? registry.DefaultKey : registry.Find(_configuredDefault)?.Key)
            ?? throw new PaymentException("No payment provider registered. Call AddPayments(...) and add at least one provider.");
        return Resolve(key);
    }

    public IPaymentProvider Get(string providerName)
    {
        var info = registry.FindByName(providerName)
            ?? throw new ProviderNotRegisteredException(providerName);
        return Resolve(info.Key);
    }

    public IPaymentProvider Get(string providerName, string version)
    {
        var info = registry.FindByKey(providerName, version)
            ?? throw new ProviderNotRegisteredException($"{providerName}@{version}");
        return Resolve(info.Key);
    }

    public IReadOnlyCollection<ProviderInfo> GetRegistered() => registry.Providers;

    private IPaymentProvider Resolve(string key)
        => serviceProvider.GetRequiredKeyedService<IPaymentProvider>(PaymentBuilder.NormalizeKey(key));
}
