using System.Net;
using eQuantic.Mapper;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Efi.Pix.Mapping;
using eQuantic.Payment.Efi.Pix.Models;
using eQuantic.Payment.Http;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Models.Results;

namespace eQuantic.Payment.Efi.Pix;

/// <summary>Charge and refund operations over the Efí Pix API (PIX only).</summary>
internal sealed class EfiPixOperations(EfiPixClient client, ProviderInfo info, IMapperFactory mappers, string? pixKey)
    : IChargeOperations, IRefundOperations
{
    public async Task<PaymentResponse<Charge>> CreateAsync(CreateChargeRequest request, CancellationToken cancellationToken = default)
    {
        if (!UnsupportedPaymentMethodType.IsBrazilian(request.Method))
        {
            return UnsupportedPaymentMethodType.Refuse(info, request.Method);
        }

        if (request.Method != PaymentMethodType.Pix)
        {
            return PaymentResponse<Charge>.Fail(info, new PaymentError
            {
                Code = UnsupportedPaymentMethodType.Code,
                Message = "The Efí Pix API only supports PIX. Register the 'cobrancas' version for boleto/credit card.",
            });
        }

        if (string.IsNullOrWhiteSpace(pixKey))
        {
            return PaymentResponse<Charge>.Fail(info, new PaymentError { Message = "EfiOptions.PixKey is required to create PIX charges." });
        }

        var cob = mappers.GetMapper<CreateChargeRequest, EfiPixCobRequest>().Map(request)!;
        cob.Chave = pixKey!;

        var txid = EfiPixId.OfCharge(request.IdempotencyKey);
        var result = await client.CreateChargeAsync(txid, cob, cancellationToken).ConfigureAwait(false);
        if (IsRepeatedId(result))
        {
            // This request was already taken: what it made is the answer, unless the key made something else.
            var first = await client.GetChargeAsync(txid, cancellationToken).ConfigureAwait(false);
            if (first.Data is { } made && !IsSameCharge(cob, made))
            {
                return ReusedIdempotencyKey.Refuse<Charge>(info, "charge", first.RawBody);
            }

            result = IsNotFound(first) ? result : first;
        }

        if (!result.IsSuccess || result.Data is null)
        {
            return PaymentResponse<Charge>.Fail(info, EfiErrorMapper.ToError(result), result.RawBody);
        }

        // The QR image lives on a separate endpoint keyed by the location id.
        string? qrImage = null;
        if (result.Data.Loc?.Id is { } locId)
        {
            var qr = await client.GetQrCodeAsync(locId, cancellationToken).ConfigureAwait(false);
            qrImage = qr.Data?.ImagemQrcode;
        }

        var context = new EfiPixChargeContext { QrCodeImageUrl = qrImage };
        var charge = mappers.GetMapper<EfiPixCobResponse, Charge, EfiPixChargeContext>(context).Map(result.Data)!;
        return PaymentResponse<Charge>.Ok(info, charge, result.RawBody);
    }

    public async Task<PaymentResponse<Charge>> GetAsync(string chargeId, CancellationToken cancellationToken = default)
    {
        var result = await client.GetChargeAsync(chargeId, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess || result.Data is null)
        {
            return PaymentResponse<Charge>.Fail(info, EfiErrorMapper.ToError(result), result.RawBody);
        }

        var charge = mappers.GetMapper<EfiPixCobResponse, Charge, EfiPixChargeContext>(new EfiPixChargeContext()).Map(result.Data)!;
        return PaymentResponse<Charge>.Ok(info, charge, result.RawBody);
    }

    public Task<PaymentResponse<Charge>> CaptureAsync(string chargeId, Money? amount = null, CancellationToken cancellationToken = default)
        => Task.FromResult(PaymentResponse<Charge>.Fail(info, new PaymentError { Message = "PIX charges are not captured (they settle directly on payment)." }));

    public Task<PaymentResponse<Charge>> CancelAsync(string chargeId, CancellationToken cancellationToken = default)
        => Task.FromResult(PaymentResponse<Charge>.Fail(info, new PaymentError { Message = "Canceling a PIX charge is not supported by this client; let it expire instead." }));

    async Task<PaymentResponse<Refund>> IRefundOperations.CreateAsync(RefundRequest request, CancellationToken cancellationToken)
    {
        // A Pix refund (devolucao) targets the end-to-end id of the settled payment, obtained from the charge.
        var chargeResult = await client.GetChargeAsync(request.ChargeId, cancellationToken).ConfigureAwait(false);
        if (!chargeResult.IsSuccess || chargeResult.Data is null)
        {
            return PaymentResponse<Refund>.Fail(info, EfiErrorMapper.ToError(chargeResult), chargeResult.RawBody);
        }

        var received = chargeResult.Data.Pix?.FirstOrDefault();
        if (received?.EndToEndId is not { } e2eId)
        {
            return PaymentResponse<Refund>.Fail(info, new PaymentError { Message = $"PIX charge '{request.ChargeId}' has no settled payment to refund." });
        }

        var amount = (request.Amount?.Amount ?? EfiPixChargeMapper.ParseAmount(received.Valor));
        var body = new EfiPixDevolucaoRequest { Valor = amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) };
        var refundId = EfiPixId.OfRefund(request.IdempotencyKey);

        // A retry finds its refund in the charge. Sent again, a whole one could be refused for exceeding the payment
        // before Efí looks at its id.
        if (received.Devolucoes?.FirstOrDefault(refund => refund.Id == refundId) is { } listed)
        {
            return IsSameAmount(listed.Valor, body.Valor)
                ? Refunded(request, listed, chargeResult.RawBody)
                : ReusedIdempotencyKey.Refuse<Refund>(info, "refund", chargeResult.RawBody);
        }

        var result = await client.CreateRefundAsync(e2eId, refundId, body, cancellationToken).ConfigureAwait(false);
        if (IsRepeatedId(result))
        {
            var first = await client.GetRefundAsync(e2eId, refundId, cancellationToken).ConfigureAwait(false);
            if (first.Data is { } made && !IsSameAmount(made.Valor, body.Valor))
            {
                return ReusedIdempotencyKey.Refuse<Refund>(info, "refund", first.RawBody);
            }

            result = IsNotFound(first) ? result : first;
        }

        if (!result.IsSuccess || result.Data is null)
        {
            return PaymentResponse<Refund>.Fail(info, EfiErrorMapper.ToError(result), result.RawBody);
        }

        return Refunded(request, result.Data, result.RawBody);
    }

    private PaymentResponse<Refund> Refunded(RefundRequest request, EfiPixDevolucao made, string? rawBody)
    {
        var refund = mappers.GetMapper<EfiPixDevolucao, Refund>().Map(made)!;
        return PaymentResponse<Refund>.Ok(info, new Refund
        {
            Id = refund.Id,
            ChargeId = request.ChargeId,
            Amount = refund.Amount,
            Status = refund.Status,
            ProviderStatus = refund.ProviderStatus,
            CreatedAt = refund.CreatedAt,
        }, rawBody);
    }

    /// <summary>
    /// Efí refuses an id already used with 409, whether the request is the same or not. An id with no key behind it is
    /// random, so there it can only be this same request, sent again on the way.
    /// </summary>
    private static bool IsRepeatedId<T>(ApiResult<T> result) => result.StatusCode == (int)HttpStatusCode.Conflict;

    /// <summary>
    /// The id is used and nothing is read by it: the first try is not there to read yet, or the id was used elsewhere, as by
    /// another account of the same company. Which one is not known, so Efí's own refusal is the answer, and not that the
    /// key was reused: a consumer told so would send a new key, and could charge twice.
    /// </summary>
    private static bool IsNotFound<T>(ApiResult<T> result)
        => result.StatusCode == (int)HttpStatusCode.NotFound
            || EfiErrorMapper.ToError(result).Code is "cobranca_nao_encontrada" or "devolucao_nao_encontrada";

    /// <summary>
    /// Whether <paramref name="made"/> is what <paramref name="asked"/> asks for, in all that came in the request. The
    /// receiver's Pix key is the registration's: changed between a try and its retry, the request is still the same.
    /// </summary>
    private static bool IsSameCharge(EfiPixCobRequest asked, EfiPixCobResponse made)
        => IsSameAmount(made.Valor?.Original, asked.Valor.Original)
            && made.Calendario?.Expiracao == asked.Calendario.Expiracao
            && IsSameText(made.Devedor?.Cpf, asked.Devedor?.Cpf)
            && IsSameText(made.Devedor?.Cnpj, asked.Devedor?.Cnpj)
            && IsSameText(made.Devedor?.Nome, asked.Devedor?.Nome)
            && IsSameText(made.SolicitacaoPagador, asked.SolicitacaoPagador);

    private static bool IsSameAmount(string? one, string? other) => EfiPixChargeMapper.ParseAmount(one) == EfiPixChargeMapper.ParseAmount(other);

    private static bool IsSameText(string? one, string? other)
        => string.Equals((one ?? string.Empty).Trim(), (other ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
}
