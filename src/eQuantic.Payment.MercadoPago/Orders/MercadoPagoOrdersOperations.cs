using eQuantic.Mapper;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Http;
using eQuantic.Payment.MercadoPago.Orders.Mapping;
using eQuantic.Payment.MercadoPago.Orders.Models;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Models.Results;

namespace eQuantic.Payment.MercadoPago.Orders;

/// <summary>Charge and refund operations over the Mercado Pago Orders API (<c>/v1/orders</c>).</summary>
internal sealed class MercadoPagoOrdersOperations(MercadoPagoOrdersClient client, ProviderInfo info, IMapperFactory mappers)
    : IChargeOperations, IRefundOperations
{
    public async Task<PaymentResponse<Charge>> CreateAsync(CreateChargeRequest request, CancellationToken cancellationToken = default)
    {
        if (!UnsupportedPaymentMethodType.IsBrazilian(request.Method))
        {
            return UnsupportedPaymentMethodType.Refuse(info, request.Method);
        }

        if (MercadoPagoRequirements.MissingFromOrder(request) is { } part)
        {
            return MissingPaymentData.Refuse<Charge>(info, part, MercadoPagoRequirements.Purpose(request.Method));
        }

        var body = mappers.GetMapper<CreateChargeRequest, MercadoPagoOrderRequest>().Map(request)!;
        var result = await client.CreateOrderAsync(body, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        return MapCharge(result);
    }

    public async Task<PaymentResponse<Charge>> GetAsync(string chargeId, CancellationToken cancellationToken = default)
    {
        var result = await client.GetOrderAsync(chargeId, cancellationToken).ConfigureAwait(false);
        return MapCharge(result);
    }

    public Task<PaymentResponse<Charge>> CaptureAsync(string chargeId, Money? amount = null, CancellationToken cancellationToken = default)
        => CaptureAsync(new CaptureRequest { ChargeId = chargeId, Amount = amount }, cancellationToken);

    /// <remarks>
    /// The Orders API captures what was authorized and takes no amount, so one is compared with it first, and any other is refused.
    /// </remarks>
    public async Task<PaymentResponse<Charge>> CaptureAsync(CaptureRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Amount is { } asked)
        {
            var order = await client.GetOrderAsync(request.ChargeId, cancellationToken).ConfigureAwait(false);
            if (!order.IsSuccess || order.Data is null)
            {
                return PaymentResponse<Charge>.Fail(info, MercadoPagoErrorMapper.ToError(order), order.RawBody);
            }

            var authorized = Money.FromDecimal(MercadoPagoOrderWire.ParseAmount(order.Data.TotalAmount), asked.Currency);
            if (asked != authorized)
            {
                return PartialCapture.Refuse(info, asked, authorized);
            }
        }

        var result = await client.CaptureOrderAsync(request.ChargeId, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        return MapCharge(result);
    }

    public Task<PaymentResponse<Charge>> CancelAsync(string chargeId, CancellationToken cancellationToken = default)
        => CancelAsync(new CancelRequest { ChargeId = chargeId }, cancellationToken);

    public async Task<PaymentResponse<Charge>> CancelAsync(CancelRequest request, CancellationToken cancellationToken = default)
    {
        var result = await client.CancelOrderAsync(request.ChargeId, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        return MapCharge(result);
    }

    async Task<PaymentResponse<Refund>> IRefundOperations.CreateAsync(RefundRequest request, CancellationToken cancellationToken)
    {
        // A full refund has no body. A partial one names the payment inside the order, which only the order says.
        MercadoPagoOrderRefundRequest? body = null;
        if (request.Amount is { } amount)
        {
            var order = await client.GetOrderAsync(request.ChargeId, cancellationToken).ConfigureAwait(false);
            if (!order.IsSuccess || order.Data is null)
            {
                return PaymentResponse<Refund>.Fail(info, MercadoPagoErrorMapper.ToError(order), order.RawBody);
            }

            if (order.Data.Transactions?.Payments?.FirstOrDefault()?.Id is not { Length: > 0 } paymentId)
            {
                return PaymentResponse<Refund>.Fail(info, new PaymentError { Message = $"Order '{request.ChargeId}' has no payment to refund." }, order.RawBody);
            }

            body = new MercadoPagoOrderRefundRequest
            {
                Transactions = [new MercadoPagoOrderRefundTransactionRequest { Id = paymentId, Amount = MercadoPagoOrderWire.ToAmount(amount.Amount) }],
            };
        }

        var result = await client.RefundOrderAsync(request.ChargeId, body, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess || result.Data is null)
        {
            return PaymentResponse<Refund>.Fail(info, MercadoPagoErrorMapper.ToError(result), result.RawBody);
        }

        var refund = mappers.GetMapper<MercadoPagoOrderResponse, Refund>().Map(result.Data)!;
        return PaymentResponse<Refund>.Ok(info, refund, result.RawBody);
    }

    private PaymentResponse<Charge> MapCharge(ApiResult<MercadoPagoOrderResponse> result)
    {
        if (!result.IsSuccess || result.Data is null)
        {
            return PaymentResponse<Charge>.Fail(info, MercadoPagoErrorMapper.ToError(result), result.RawBody);
        }

        var charge = mappers.GetMapper<MercadoPagoOrderResponse, Charge>().Map(result.Data)!;
        return PaymentResponse<Charge>.Ok(info, charge, result.RawBody);
    }
}
