using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Tests.Fakes;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>What a call is answered by a gateway, and what the developer must read in it.</summary>
/// <param name="Answers">The endpoints the call reaches, with what the reference shows for each.</param>
/// <param name="Status">The unified status it has to come back with.</param>
/// <param name="Asks">A text the last request must carry, such as an amount in the gateway's own unit.</param>
public sealed record Exchange(Action<DocumentedGateway> Answers, PaymentStatus Status, string? Asks = null);

/// <summary>
/// One provider, at one version, as <see cref="GatewayContractTests"/> runs it. An operation left null is one the
/// gateway does not take, and has to be refused with a message, and nothing sent.
/// </summary>
public sealed record GatewayContract(string Name, Func<DocumentedGateway, IPaymentProvider> Build)
{
    /// <summary>The methods it takes, each with the answer to its creation. The first is the one read, refunded and canceled.</summary>
    public required IReadOnlyList<(PaymentMethodType Method, string Id, Exchange Exchange)> Creates { get; init; }

    public Exchange? Read { get; init; }

    public required Exchange WholeRefund { get; init; }

    public required Exchange PartRefund { get; init; }

    public Exchange? Cancel { get; init; }

    /// <summary>False where the reference documents only a boleto's link in the answer to its creation, not its line.</summary>
    public bool GivesTheBoletoLine { get; init; } = true;

    /// <summary>False where the reference documents a Pix's code only in the answer to its creation, not in a read.</summary>
    public bool ReadsThePixCode { get; init; } = true;

    public override string ToString() => Name;
}
