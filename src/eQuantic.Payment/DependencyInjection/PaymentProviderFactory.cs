using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Exceptions;
using eQuantic.Payment.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.DependencyInjection;

internal sealed class PaymentProviderFactory(IServiceProvider serviceProvider, IOptions<PaymentSettings> settings)
    : IPaymentProviderFactory
{
    // Read here, so a program with no host to check them at startup finds out when it first asks for the gateways.
    private readonly PaymentSettings _settings = settings.Value;

    private PaymentGateways Gateways => _settings.Gateways;

    public IPaymentProvider GetDefault()
    {
        var key = (_settings.Default is null ? Gateways.DefaultKey : Gateways.Find(_settings.Default)?.Key)
            ?? throw new PaymentException(NoneRegistered());
        return Resolve(key);
    }

    public IPaymentProvider Get(string providerName)
    {
        var info = Gateways.FindByName(providerName)
            ?? throw new ProviderNotRegisteredException(providerName);
        return Resolve(info.Key);
    }

    public IPaymentProvider Get(string providerName, string version)
    {
        var info = Gateways.FindByKey(providerName, version)
            ?? throw new ProviderNotRegisteredException($"{providerName}@{version}");
        return Resolve(info.Key);
    }

    public IReadOnlyCollection<ProviderInfo> GetRegistered() => Gateways.Providers;

    private string NoneRegistered()
        => Gateways.LeftOut() is { Length: > 0 } leftOut
            ? $"No payment provider registered.{leftOut}"
            : "No payment provider registered. Call AddPayments(...) and add at least one provider.";

    private IPaymentProvider Resolve(string key)
        => serviceProvider.GetRequiredKeyedService<IPaymentProvider>(PaymentBuilder.NormalizeKey(key));
}
