using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;

namespace eQuantic.Payment.MercadoPago;

/// <summary>What Mercado Pago's references mark as required for each method, in the words of the unified request.</summary>
internal static class MercadoPagoRequirements
{
    /// <summary>The first thing <paramref name="request"/> lacks for <c>POST /v1/payments</c>, or null when it has all of it.</summary>
    public static string? MissingFromPayment(CreateChargeRequest request)
        => MissingPaymentData.First((request.Customer, "CreateChargeRequest.Customer")) ?? MissingFromCard(request);

    /// <summary>The first thing <paramref name="request"/> lacks for <c>POST /v1/orders</c>, or null when it has all of it.</summary>
    public static string? MissingFromOrder(CreateChargeRequest request) => request.Method switch
    {
        PaymentMethodType.Pix => MissingPaymentData.First((request.Customer, "CreateChargeRequest.Customer")),
        PaymentMethodType.Boleto => MissingPaymentData.First(
            (request.Customer, "CreateChargeRequest.Customer"),
            (request.Customer?.DocumentDigits, "CreateChargeRequest.Customer.Document"),
            (request.Customer?.Address, "CreateChargeRequest.Customer.Address"),
            (request.Customer?.Address?.Neighborhood, "the neighborhood in CreateChargeRequest.Customer.Address.Line1")),
        _ => MissingFromCard(request),
    };

    /// <summary>What the request is for, as a refusal says it.</summary>
    public static string Purpose(PaymentMethodType method) => method switch
    {
        PaymentMethodType.Boleto => "to issue a boleto",
        PaymentMethodType.Pix => "to create a Pix",
        _ => "to charge a card",
    };

    // Mercado Pago never takes a card's number: only the token its own scripts make of it, and the brand beside it.
    private static string? MissingFromCard(CreateChargeRequest request)
        => request.Method is PaymentMethodType.CreditCard or PaymentMethodType.DebitCard
            ? MissingPaymentData.First(
                (request.Card?.Token, "CreateChargeRequest.Card.Token"),
                (request.Card?.Brand, "CreateChargeRequest.Card.Brand"))
            : null;
}
