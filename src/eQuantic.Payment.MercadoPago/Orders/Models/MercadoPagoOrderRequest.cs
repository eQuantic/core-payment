using eQuantic.Payment.MercadoPago.Payments.Models;

namespace eQuantic.Payment.MercadoPago.Orders.Models;

// Faithful wire models for the Mercado Pago Orders API request (POST /v1/orders), mirroring the reference 1:1.
// Serialized as snake_case; null omitted. NOTE: monetary amounts are STRINGS (e.g. "150.00"), not numbers.

/// <summary>Request body for <c>POST /v1/orders</c>.</summary>
public sealed class MercadoPagoOrderRequest
{
    /// <summary>For online payments: <c>online</c>.</summary>
    public string Type { get; set; } = "online";

    /// <summary>Total amount as a string, e.g. <c>"150.00"</c>.</summary>
    public string TotalAmount { get; set; } = string.Empty;

    /// <summary>Required. At most 64 characters: letters, digits, hyphens and underscores.</summary>
    public string? ExternalReference { get; set; }

    /// <summary><c>automatic</c> (single stage) | <c>manual</c> (staged capture).</summary>
    public string? ProcessingMode { get; set; }

    /// <summary><c>automatic</c> | <c>manual</c>.</summary>
    public string? CaptureMode { get; set; }

    public string? Description { get; set; }

    public MercadoPagoOrderTransactionsRequest Transactions { get; set; } = new();
    public MercadoPagoOrderPayerRequest? Payer { get; set; }
}

public sealed class MercadoPagoOrderTransactionsRequest
{
    public List<MercadoPagoOrderPaymentRequest> Payments { get; set; } = [];
}

public sealed class MercadoPagoOrderPaymentRequest
{
    public string Amount { get; set; } = string.Empty;
    public MercadoPagoOrderPaymentMethodRequest PaymentMethod { get; set; } = new();

    /// <summary>
    /// How long a PIX or a boleto can be paid, as an ISO 8601 duration: <c>PT45M</c>, <c>P3D</c>. The answer's
    /// <c>date_of_expiration</c> is the moment it gives.
    /// </summary>
    public string? ExpirationTime { get; set; }
}

public sealed class MercadoPagoOrderPaymentMethodRequest
{
    /// <summary><c>pix</c>, <c>boleto</c>, card brand (<c>visa</c>, …).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary><c>bank_transfer</c> (PIX) | <c>ticket</c> (boleto) | <c>credit_card</c> | <c>debit_card</c>.</summary>
    public string Type { get; set; } = string.Empty;

    public string? Token { get; set; }
    public int? Installments { get; set; }
    public string? StatementDescriptor { get; set; }
}

public sealed class MercadoPagoOrderPayerRequest
{
    public string Email { get; set; } = string.Empty;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }

    /// <summary><c>individual</c> | <c>association</c>.</summary>
    public string? EntityType { get; set; }

    public string? CustomerId { get; set; }
    public MercadoPagoIdentification? Identification { get; set; }
    public MercadoPagoPhone? Phone { get; set; }
    public MercadoPagoOrderAddress? Address { get; set; }
}

/// <summary>The payer's address, whose fields are not the ones of the Payments API. Required for a boleto.</summary>
public sealed class MercadoPagoOrderAddress
{
    public string? ZipCode { get; set; }
    public string? StreetName { get; set; }
    public string? StreetNumber { get; set; }
    public string? Neighborhood { get; set; }

    /// <summary>UF (e.g. <c>SP</c>).</summary>
    public string? State { get; set; }

    public string? City { get; set; }
    public string? Complement { get; set; }
}

/// <summary>Request body for <c>POST /v1/orders/{id}/refund</c> of part of a payment. A full refund has no body.</summary>
public sealed class MercadoPagoOrderRefundRequest
{
    public List<MercadoPagoOrderRefundTransactionRequest> Transactions { get; set; } = [];
}

public sealed class MercadoPagoOrderRefundTransactionRequest
{
    /// <summary>The payment to refund, inside the order: <c>PAY01ABC...</c>.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The amount to refund, as a string.</summary>
    public string Amount { get; set; } = string.Empty;
}
