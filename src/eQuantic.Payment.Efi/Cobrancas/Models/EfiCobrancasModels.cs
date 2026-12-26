using System.Text.Json.Serialization;
using eQuantic.Payment.Http;

namespace eQuantic.Payment.Efi.Cobrancas.Models;

// Faithful wire models for the Efí Cobranças API (snake_case, English keys). Money is INTEGER centavos.

/// <summary>Request body for <c>POST /v1/charge/one-step</c>.</summary>
public sealed class EfiOneStepRequest
{
    public List<EfiItem> Items { get; set; } = [];
    public EfiMetadata? Metadata { get; set; }
    public EfiPaymentRequest Payment { get; set; } = new();
}

public sealed class EfiItem
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Unit value in centavos.</summary>
    public long Value { get; set; }

    public int Amount { get; set; } = 1;
}

public sealed class EfiMetadata
{
    public string? CustomId { get; set; }
    public string? NotificationUrl { get; set; }
}

public sealed class EfiPaymentRequest
{
    public EfiBankingBillet? BankingBillet { get; set; }
    public EfiCreditCard? CreditCard { get; set; }
}

public sealed class EfiBankingBillet
{
    /// <summary>Format <c>YYYY-MM-DD</c>.</summary>
    public string ExpireAt { get; set; } = string.Empty;

    public EfiCobrancasCustomer Customer { get; set; } = new();

    /// <summary>At most 4 lines of 100 characters each, separated by a line break.</summary>
    public string? Message { get; set; }
}

public sealed class EfiCreditCard
{
    /// <summary>Card token generated client-side by the Efí JS library.</summary>
    public string PaymentToken { get; set; } = string.Empty;

    public int Installments { get; set; } = 1;
    public EfiCobrancasCustomer Customer { get; set; } = new();
    public EfiCobrancasAddress? BillingAddress { get; set; }
}

public sealed class EfiCobrancasCustomer
{
    public string? Name { get; set; }
    public string? Cpf { get; set; }
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public EfiJuridicalPerson? JuridicalPerson { get; set; }
    public EfiCobrancasAddress? Address { get; set; }
}

public sealed class EfiJuridicalPerson
{
    public string? CorporateName { get; set; }
    public string? Cnpj { get; set; }
}

public sealed class EfiCobrancasAddress
{
    public string? Street { get; set; }
    public string? Number { get; set; }
    public string? Neighborhood { get; set; }
    public string? Zipcode { get; set; }
    public string? City { get; set; }
    public string? Complement { get; set; }
    public string? State { get; set; }
}

/// <summary>Envelope for Cobranças responses (<c>{ code, data }</c>).</summary>
public sealed class EfiOneStepResponse
{
    public int Code { get; set; }
    public EfiChargeData? Data { get; set; }
}

public sealed class EfiChargeData
{
    /// <summary>Charge id (integer; occasionally a string in card responses — read tolerantly).</summary>
    public long ChargeId { get; set; }

    public string? Status { get; set; }

    /// <summary>Total in centavos.</summary>
    public long Total { get; set; }

    /// <summary>Your own reference, sent as <c>metadata.custom_id</c>. On a read only.</summary>
    public string? CustomId { get; set; }

    /// <summary>The method's name on a creation, and an object with the method's data on a read.</summary>
    [JsonConverter(typeof(EfiChargePaymentConverter))]
    public EfiChargePayment? Payment { get; set; }

    public string? Barcode { get; set; }
    public EfiPixOnBoleto? Pix { get; set; }
    public string? Link { get; set; }
    public string? BilletLink { get; set; }
    public EfiPdf? Pdf { get; set; }
    public int? Installments { get; set; }
    public long? InstallmentValue { get; set; }
    public string? ExpireAt { get; set; }
    public string? CreatedAt { get; set; }
}

public sealed class EfiPixOnBoleto
{
    public string? Qrcode { get; set; }
    public string? QrcodeImage { get; set; }
}

public sealed class EfiPdf
{
    public string? Charge { get; set; }
}

/// <summary>
/// How a charge is paid. A creation answers only the method's name (<c>"payment": "credit_card"</c>), which reads as an
/// object with the <see cref="Method"/> alone.
/// </summary>
public sealed class EfiChargePayment
{
    /// <summary><c>banking_billet</c> | <c>credit_card</c>.</summary>
    public string? Method { get; set; }

    public string? Message { get; set; }
    public string? CreatedAt { get; set; }
    public EfiPaidBankingBillet? BankingBillet { get; set; }
    public EfiPaidCreditCard? CreditCard { get; set; }
}

/// <summary>The boleto of a charge that was read.</summary>
public sealed class EfiPaidBankingBillet
{
    /// <summary>The digitable line, despite its name.</summary>
    public string? Barcode { get; set; }

    public EfiPixOnBoleto? Pix { get; set; }
    public string? Link { get; set; }
    public EfiPdf? Pdf { get; set; }

    /// <summary>Format <c>YYYY-MM-DD</c>.</summary>
    public string? ExpireAt { get; set; }
}

/// <summary>The card of a charge that was read.</summary>
public sealed class EfiPaidCreditCard
{
    /// <summary>The number with its middle hidden: <c>544969XXXXXX8502</c>.</summary>
    public string? Mask { get; set; }

    public int? Installments { get; set; }
    public long? InstallmentValue { get; set; }
}

/// <summary>Request body for <c>POST /v1/charge/card/{id}/refund</c>.</summary>
public sealed class EfiCardRefundRequest
{
    /// <summary>In centavos. Omitted, the whole charge is refunded.</summary>
    public long? Amount { get; set; }
}

/// <summary>The answer to a card refund: <c>{ "code": 200, "data": "Reembolso em processamento" }</c>.</summary>
public sealed class EfiCardRefundResponse
{
    public int Code { get; set; }

    /// <summary>What Efí says of the refund, in words.</summary>
    [JsonConverter(typeof(LenientTextJsonConverter))]
    public string? Data { get; set; }
}
