using eQuantic.Mapper;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;

namespace eQuantic.Payment.Cielo.V3;

/// <summary>Unified <see cref="IPaymentProvider"/> adapter over the Cielo API 3.0 sales resource.</summary>
public sealed class CieloV3Provider : IPaymentProvider
{
    /// <summary>A provider with no bank for boletos, which it then refuses, whose Pix goes to production's integration.</summary>
    public CieloV3Provider(CieloClient client, IMapperFactory mappers)
        : this(client, mappers, new CieloSaleContext())
    {
    }

    /// <summary>A provider that issues boletos through the bank in <paramref name="options"/>, and Pix through the integration of its address.</summary>
    public CieloV3Provider(CieloClient client, IMapperFactory mappers, CieloOptions options)
        : this(client, mappers, CieloSaleContext.For(options))
    {
    }

    private CieloV3Provider(CieloClient client, IMapperFactory mappers, CieloSaleContext registration)
    {
        Info = new ProviderInfo(CieloDefaults.ProviderName, CieloDefaults.VersionString(CieloApiVersion.V3));
        var operations = new CieloV3Operations(client, Info, mappers, registration);
        Charges = operations;
        Refunds = operations;
        // Cielo embeds the customer inline with each sale; there is no standalone customer resource.
        Customers = new UnsupportedCustomerOperations(Info);
    }

    public ProviderInfo Info { get; }
    public IChargeOperations Charges { get; }
    public IRefundOperations Refunds { get; }
    public ICustomerOperations Customers { get; }
}
