using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;

namespace eQuantic.Payment.Asaas.V3;

/// <summary>What Asaas requires of every charge, and of a card charged by its number (<c>POST /payments</c>).</summary>
internal static class AsaasRequirements
{
    /// <summary>The first thing <paramref name="request"/> lacks, or null when it has all of it.</summary>
    public static string? Missing(CreateChargeRequest request)
    {
        var customer = request.Customer;
        var part = MissingPaymentData.First((request.CustomerId ?? (object?)customer, "CreateChargeRequest.Customer"));

        // A stored card carries its holder's data, and whether it needs the IP address is Asaas's to say.
        if (part is not null || request.Method != PaymentMethodType.CreditCard || !string.IsNullOrWhiteSpace(request.Card?.Token))
        {
            return part;
        }

        var remoteIp = request.CustomerIpAddress ?? request.Metadata?.GetValueOrDefault("remoteIp");
        return MissingPaymentData.First(
            (request.Card?.Number, "CreateChargeRequest.Card"),
            (remoteIp, "CreateChargeRequest.CustomerIpAddress"),
            (customer?.DocumentDigits, "CreateChargeRequest.Customer.Document"),
            (customer?.Phone, "CreateChargeRequest.Customer.Phone"),
            (customer?.Address, "CreateChargeRequest.Customer.Address"));
    }
}
