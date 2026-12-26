using System.Text;
using System.Text.Json;
using eQuantic.Payment.Http;
using eQuantic.Payment.Pagarme.V5.Models;

namespace eQuantic.Payment.Pagarme.V5;

/// <summary>
/// Typed client for the Pagar.me Core API v5 (<c>https://api.pagar.me/core/v5</c>).
/// Order/charge-based: payments are created as orders and managed as charges. A call that moves money carries the
/// caller's key in <c>Idempotency-Key</c>, and none without one.
/// </summary>
public class PagarmeClientV5(HttpClient httpClient) : PaymentHttpClientBase(httpClient)
{
    private static readonly JsonSerializerOptions SerializerOptions = GatewayJson.Options(JsonNamingPolicy.SnakeCaseLower);

    protected override JsonSerializerOptions JsonOptions => SerializerOptions;

    public Task<ApiResult<V5OrderResponse>> CreateOrderAsync(V5OrderRequest request, CancellationToken cancellationToken = default)
        => CreateOrderAsync(request, idempotencyKey: null, cancellationToken);

    /// <summary>Creates an order under <paramref name="idempotencyKey"/>, which Pagar.me keeps for 24 hours.</summary>
    public Task<ApiResult<V5OrderResponse>> CreateOrderAsync(V5OrderRequest request, string? idempotencyKey, CancellationToken cancellationToken)
        => SendKeyedJsonAsync<V5OrderResponse>(HttpMethod.Post, "orders", request, idempotencyKey, cancellationToken);

    public Task<ApiResult<V5OrderResponse>> GetOrderAsync(string orderId, CancellationToken cancellationToken = default)
        => SendJsonAsync<V5OrderResponse>(HttpMethod.Get, $"orders/{orderId}", null, cancellationToken);

    public Task<ApiResult<V5ChargeResponse>> GetChargeAsync(string chargeId, CancellationToken cancellationToken = default)
        => SendJsonAsync<V5ChargeResponse>(HttpMethod.Get, $"charges/{chargeId}", null, cancellationToken);

    public Task<ApiResult<V5ChargeResponse>> CaptureChargeAsync(string chargeId, long? amount = null, CancellationToken cancellationToken = default)
        => CaptureChargeAsync(chargeId, amount, idempotencyKey: null, cancellationToken);

    /// <summary>Captures a charge under <paramref name="idempotencyKey"/>. Pagar.me's reference of the capture does not list the key.</summary>
    public Task<ApiResult<V5ChargeResponse>> CaptureChargeAsync(string chargeId, long? amount, string? idempotencyKey, CancellationToken cancellationToken)
        => SendKeyedJsonAsync<V5ChargeResponse>(HttpMethod.Post, $"charges/{chargeId}/capture", new V5CaptureRequest { Amount = amount }, idempotencyKey, cancellationToken);

    /// <summary>Cancels a pending charge or refunds a paid one (v5 uses DELETE for both; pass <paramref name="amount"/> for partial refund).</summary>
    public Task<ApiResult<V5ChargeResponse>> CancelChargeAsync(string chargeId, long? amount = null, CancellationToken cancellationToken = default)
        => CancelChargeAsync(chargeId, amount, idempotencyKey: null, cancellationToken);

    /// <summary>
    /// Cancels or refunds a charge under <paramref name="idempotencyKey"/>. Pagar.me's reference of the cancel does not list
    /// the key.
    /// </summary>
    public Task<ApiResult<V5ChargeResponse>> CancelChargeAsync(string chargeId, long? amount, string? idempotencyKey, CancellationToken cancellationToken)
        => SendKeyedJsonAsync<V5ChargeResponse>(HttpMethod.Delete, $"charges/{chargeId}", amount is null ? null : new V5CancelRequest { Amount = amount }, idempotencyKey, cancellationToken);

    public Task<ApiResult<V5CustomerResponse>> CreateCustomerAsync(V5CustomerRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<V5CustomerResponse>(HttpMethod.Post, "customers", request, cancellationToken);

    public Task<ApiResult<V5CustomerResponse>> GetCustomerAsync(string customerId, CancellationToken cancellationToken = default)
        => SendJsonAsync<V5CustomerResponse>(HttpMethod.Get, $"customers/{customerId}", null, cancellationToken);

    private Task<ApiResult<TResponse>> SendKeyedJsonAsync<TResponse>(HttpMethod method, string path, object? body, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(method, path);
        if (PagarmeV5Retry.IsKey(idempotencyKey))
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        }

        return SendAsync<TResponse>(request, cancellationToken);
    }
}
