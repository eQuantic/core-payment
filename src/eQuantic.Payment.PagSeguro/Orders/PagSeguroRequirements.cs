using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;

namespace eQuantic.Payment.PagSeguro.Orders;

/// <summary>What PagBank's reference marks as required on <c>POST /orders</c>, in the words of the unified request.</summary>
internal static class PagSeguroRequirements
{
    /// <summary>The first thing <paramref name="request"/> lacks, or null when it has all of it.</summary>
    public static string? Missing(CreateChargeRequest request)
    {
        var customer = request.Customer;
        return MissingPaymentData.First(
                (customer, "CreateChargeRequest.Customer"),
                (customer?.DocumentDigits, "CreateChargeRequest.Customer.Document"))
            ?? request.Method switch
            {
                PaymentMethodType.Boleto => MissingPaymentData.First(
                    (customer?.Address, "CreateChargeRequest.Customer.Address"),
                    (customer?.Address?.Neighborhood ?? customer?.Address?.Line2, "the neighborhood in CreateChargeRequest.Customer.Address.Line1")),
                PaymentMethodType.CreditCard => MissingPaymentData.First((request.Card, "CreateChargeRequest.Card")),
                PaymentMethodType.DebitCard => MissingPaymentData.First(
                    (request.Card, "CreateChargeRequest.Card"),
                    (request.Card?.Authentication is { HasResult: true } ? request.Card.Authentication : null, "CardDetails.Authentication")),
                _ => null,
            };
    }
}
