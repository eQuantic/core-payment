namespace eQuantic.Payment.DependencyInjection;

/// <summary>What the application's configuration says about its gateways, read once.</summary>
internal sealed class PaymentSettings
{
    /// <summary>The section every application's configuration can have, named after the product.</summary>
    public const string SectionName = "eQuanticPayment";

    /// <summary>The default gateway, as <c>name</c> or <c>name@version</c>; null when the configuration does not say.</summary>
    public string? Default { get; set; }

    /// <summary>Where <see cref="Default"/> is in the configuration, for the message that says it is wrong.</summary>
    public string DefaultPath { get; set; } = $"{SectionName}:{nameof(Default)}";
}
