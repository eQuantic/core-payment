using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;

namespace eQuantic.Payment.Cielo.V3;

/// <summary>What Cielo's reference marks as required on <c>POST /1/sales/</c>, in the words of the unified request.</summary>
internal static class CieloRequirements
{
    /// <summary>The first thing <paramref name="request"/>, or the registration, lacks, or null when they have all of it.</summary>
    public static string? Missing(CreateChargeRequest request, CieloSaleContext registration) => request.Method switch
    {
        PaymentMethodType.Boleto => MissingPaymentData.First(
            (registration.BoletoProvider, "CieloOptions.BoletoProvider"),
            (request.Customer?.Address, "CreateChargeRequest.Customer.Address"),
            (request.Customer?.Address?.Neighborhood, "the neighborhood in CreateChargeRequest.Customer.Address.Line1")),
        PaymentMethodType.CreditCard => MissingFromCard(request),
        PaymentMethodType.DebitCard => MissingFromCard(request) ?? MissingPaymentData.First(
            (request.Card?.Authentication is { HasResult: true } ? request.Card.Authentication : null, "CardDetails.Authentication")),
        _ => null,
    };

    /// <summary>What the request is for, as a refusal says it.</summary>
    public static string Purpose(PaymentMethodType method) => method switch
    {
        PaymentMethodType.Boleto => "to issue a boleto",
        PaymentMethodType.DebitCard => "to charge a debit card",
        _ => "to charge a card",
    };

    private static string? MissingFromCard(CreateChargeRequest request)
        => MissingPaymentData.First((request.Card, "CreateChargeRequest.Card"), (request.Card?.Brand, "CreateChargeRequest.Card.Brand"));
}
