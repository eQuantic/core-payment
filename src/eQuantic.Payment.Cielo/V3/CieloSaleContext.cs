namespace eQuantic.Payment.Cielo.V3;

/// <summary>What a sale takes from the registration rather than from the charge: who processes its Pix and its boleto.</summary>
public sealed class CieloSaleContext
{
    public string PixProvider { get; init; } = CieloDefaults.PixProvider;

    /// <inheritdoc cref="CieloOptions.BoletoProvider"/>
    public string? BoletoProvider { get; init; }

    /// <summary>
    /// The context of a registration. Cielo's sandbox, recognized by its address, takes a provider of its own for a Pix.
    /// </summary>
    internal static CieloSaleContext For(CieloOptions options) => new()
    {
        BoletoProvider = options.BoletoProvider,
        PixProvider = options.BaseUrl?.Contains("sandbox", StringComparison.OrdinalIgnoreCase) == true
            ? CieloDefaults.SandboxPixProvider
            : CieloDefaults.PixProvider,
    };
}
