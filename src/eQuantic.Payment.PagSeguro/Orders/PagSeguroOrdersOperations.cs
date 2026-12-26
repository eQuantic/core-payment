using eQuantic.Payment.PagSeguro.Orders.Mapping;
using eQuantic.Mapper;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Http;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Models.Results;
using eQuantic.Payment.PagSeguro.Orders.Models;

namespace eQuantic.Payment.PagSeguro.Orders;

/// <summary>Charge and refund operations over the PagSeguro Orders/Charges API.</summary>
internal sealed class PagSeguroOrdersOperations(PagSeguroOrdersClient client, ProviderInfo info, IMapperFactory mappers)
    : IChargeOperations, IRefundOperations
{
    public async Task<PaymentResponse<Charge>> CreateAsync(CreateChargeRequest request, CancellationToken cancellationToken = default)
    {
        if (!UnsupportedPaymentMethodType.IsBrazilian(request.Method))
        {
            return UnsupportedPaymentMethodType.Refuse(info, request.Method);
        }

        if (PagSeguroRequirements.Missing(request) is { } part)
        {
            return MissingPaymentData.Refuse<Charge>(info, part, PagSeguroRequirements.Purpose(request.Method));
        }

        var body = mappers.GetMapper<CreateChargeRequest, PagSeguroOrderRequest>().Map(request)!;
        var result = await client.CreateOrderAsync(body, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess || result.Data is null)
        {
            return PaymentResponse<Charge>.Fail(info, PagSeguroErrorMapper.ToError(result), result.RawBody);
        }

        var charge = mappers.GetMapper<PagSeguroOrderResponse, Charge>().Map(result.Data);
        return charge is null
            ? PaymentResponse<Charge>.Fail(info, new PaymentError { Message = "Order created without a charge or QR code.", HttpStatusCode = result.StatusCode }, result.RawBody)
            : PaymentResponse<Charge>.Ok(info, charge, result.RawBody);
    }

    public async Task<PaymentResponse<Charge>> GetAsync(string chargeId, CancellationToken cancellationToken = default)
    {
        // Card/boleto ids are charges (CHAR_); a PIX is known by its order (ORDE_).
        if (!IsOrder(chargeId))
        {
            var chargeResult = await client.GetChargeAsync(chargeId, cancellationToken).ConfigureAwait(false);
            return MapCharge(chargeResult, chargeId);
        }

        var orderResult = await client.GetOrderAsync(chargeId, cancellationToken).ConfigureAwait(false);
        if (!orderResult.IsSuccess || orderResult.Data is null)
        {
            return PaymentResponse<Charge>.Fail(info, PagSeguroErrorMapper.ToError(orderResult), orderResult.RawBody);
        }

        var charge = mappers.GetMapper<PagSeguroOrderResponse, Charge>().Map(orderResult.Data);
        return charge is null
            ? PaymentResponse<Charge>.Fail(info, new PaymentError { Message = $"Order '{chargeId}' has no charge or QR code.", HttpStatusCode = orderResult.StatusCode }, orderResult.RawBody)
            : PaymentResponse<Charge>.Ok(info, charge, orderResult.RawBody);
    }

    public Task<PaymentResponse<Charge>> CaptureAsync(string chargeId, Money? amount = null, CancellationToken cancellationToken = default)
        => CaptureAsync(new CaptureRequest { ChargeId = chargeId, Amount = amount }, cancellationToken);

    public async Task<PaymentResponse<Charge>> CaptureAsync(CaptureRequest request, CancellationToken cancellationToken = default)
    {
        var (payment, failure) = await FindPaymentAsync<Charge>(request.ChargeId, "capture", static _ => true, cancellationToken).ConfigureAwait(false);
        if (payment is null)
        {
            return failure!;
        }

        var result = await client.CaptureChargeAsync(payment, request.Amount?.AmountInCents, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        return MapCharge(result, request.ChargeId);
    }

    public Task<PaymentResponse<Charge>> CancelAsync(string chargeId, CancellationToken cancellationToken = default)
        => CancelAsync(new CancelRequest { ChargeId = chargeId }, cancellationToken);

    public async Task<PaymentResponse<Charge>> CancelAsync(CancelRequest request, CancellationToken cancellationToken = default)
    {
        var (payment, failure) = await FindPaymentAsync<Charge>(request.ChargeId, "cancel", static _ => true, cancellationToken).ConfigureAwait(false);
        if (payment is null)
        {
            return failure!;
        }

        var result = await client.CancelChargeAsync(payment, amount: null, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        return MapCharge(result, request.ChargeId);
    }

    async Task<PaymentResponse<Refund>> IRefundOperations.CreateAsync(RefundRequest request, CancellationToken cancellationToken)
    {
        var (payment, failure) = await FindPaymentAsync<Refund>(request.ChargeId, "refund", WasPaid, cancellationToken).ConfigureAwait(false);
        if (payment is null)
        {
            return failure!;
        }

        var result = await client.CancelChargeAsync(payment, request.Amount?.AmountInCents, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess || result.Data is null)
        {
            return PaymentResponse<Refund>.Fail(info, PagSeguroErrorMapper.ToError(result), result.RawBody);
        }

        var context = new PagSeguroChargeContext { ChargeId = request.ChargeId, Amount = request.Amount };
        var refund = mappers.GetMapper<PagSeguroChargeResponse, Refund, PagSeguroChargeContext>(context).Map(result.Data)!;
        return PaymentResponse<Refund>.Ok(info, refund, result.RawBody);
    }

    private static bool IsOrder(string chargeId) => chargeId.StartsWith("ORDE_", StringComparison.OrdinalIgnoreCase);

    private static bool WasPaid(PagSeguroChargeResponse charge)
        => charge.Amount?.Summary?.Paid > 0 || string.Equals(charge.Status, "PAID", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// PagBank's own id for the payment (<c>CHAR_</c>), which is what it captures, cancels and refunds. A PIX is known
    /// by its order's, so the order is read for it. One with no payment to act on is a failure, and nothing is sent.
    /// </summary>
    private async Task<(string? Payment, PaymentResponse<T>? Failure)> FindPaymentAsync<T>(
        string chargeId, string action, Func<PagSeguroChargeResponse, bool> accepts, CancellationToken cancellationToken)
    {
        if (!IsOrder(chargeId))
        {
            return (chargeId, null);
        }

        var order = await client.GetOrderAsync(chargeId, cancellationToken).ConfigureAwait(false);
        if (!order.IsSuccess || order.Data is null)
        {
            return (null, PaymentResponse<T>.Fail(info, PagSeguroErrorMapper.ToError(order), order.RawBody));
        }

        return order.Data.Charges?.FirstOrDefault(accepts) is { } payment
            ? (payment.Id, null)
            : (null, PaymentResponse<T>.Fail(info, new PaymentError { Message = $"Charge '{chargeId}' has no payment to {action}." }, order.RawBody));
    }

    private PaymentResponse<Charge> MapCharge(ApiResult<PagSeguroChargeResponse> result, string chargeId)
    {
        if (!result.IsSuccess || result.Data is null)
        {
            return PaymentResponse<Charge>.Fail(info, PagSeguroErrorMapper.ToError(result), result.RawBody);
        }

        var context = new PagSeguroChargeContext { ChargeId = chargeId };
        var charge = mappers.GetMapper<PagSeguroChargeResponse, Charge, PagSeguroChargeContext>(context).Map(result.Data)!;
        return PaymentResponse<Charge>.Ok(info, charge, result.RawBody);
    }
}
