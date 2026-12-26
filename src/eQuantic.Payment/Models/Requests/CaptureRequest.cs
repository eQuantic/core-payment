namespace eQuantic.Payment.Models.Requests;

/// <summary>Provider-agnostic capture of a card charge that was only authorized.</summary>
public sealed class CaptureRequest
{
    /// <summary>Provider charge id returned in <c>Charge.Id</c>.</summary>
    public required string ChargeId { get; init; }

    /// <summary>
    /// Amount to capture; omit to capture what was authorized. Adyen requires it, so code that serves every gateway
    /// always gives it. Asaas and Mercado Pago's Orders API capture only the whole amount, and refuse less with
    /// <c>partial_capture_unsupported</c>.
    /// </summary>
    public Money? Amount { get; init; }

    /// <summary>
    /// The key the gateway recognizes a retry of this request by, answering it with the first one's result
    /// instead of acting twice. One key per operation: derive it from your own id for the attempt and the
    /// operation (<c>attempt-42:create</c>, <c>attempt-42:refund</c>), and reuse it only to retry that same
    /// request, since a gateway refuses a key reused with other parameters. At most 64 characters. Gateways
    /// without idempotency keys ignore it, and those that need one send a fresh key when it is omitted.
    /// </summary>
    public string? IdempotencyKey { get; init; }
}
