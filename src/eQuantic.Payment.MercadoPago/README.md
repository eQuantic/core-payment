# eQuantic.Payment.MercadoPago

Mercado Pago for [eQuantic.Payment](https://github.com/eQuantic/core-payment). A typed client for Mercado Pago's two payment APIs and the adapter that speaks eQuantic.Payment's unified model: Pix, boleto and cards, refunds and customers.

## Install

```bash
dotnet add package eQuantic.Payment.MercadoPago
```

## Register

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.MercadoPago;

services.AddPayments(payments => payments
    .AddMercadoPago(o =>
    {
        o.AccessToken = configuration["MercadoPago:AccessToken"]!;
        o.Version     = MercadoPagoApiVersion.Payments;
    }, asDefault: true));
```

The provider then answers through `IPaymentProvider`, from `IPaymentProviderFactory.Get("mercadopago")` or as
the default, and every response names the version that answered.

Which gateway is the default can be a setting instead of code: `eQuanticPayment:Default` as `mercadopago`, in
`appsettings.json` or in the environment (`eQuanticPayment__Default=mercadopago`), makes it this one. [How the setting
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

## Versions

| Option | In the setting | What it talks to |
|---|---|---|
| `MercadoPagoApiVersion.Payments` (default) | `mercadopago@payments` | `/v1/payments`: numeric ids, decimal amounts |
| `MercadoPagoApiVersion.Orders` | `mercadopago@orders` | `/v1/orders`: string ids, string amounts, its own statuses |

## Good to know

- Cards go by the token Mercado Pago's script makes (`Card.Token`), and need `CardDetails.Brand`, which Mercado Pago takes as the `payment_method_id` (`visa`, `debvisa`…).
- `X-Idempotency-Key` is the request's `IdempotencyKey`. Without one, the Orders API gets a fresh key on every call, and the Payments API on a create or a refund; a Payments capture or cancel, which updates the payment in place, then carries none.
- A refund that worked reads `Refunded`, whole or in part. A partial one through the Orders API reads the order first, to name the payment inside it.
- The Orders API captures the whole amount authorized: a capture for any other is refused with `partial_capture_unsupported`.
- A boleto stays payable through the end of its due date in Brazil. Through the Orders API it needs the payer's document and the address with its neighborhood, and falls due 1 to 30 days from the attempt.
- What is missing is answered with `payment_data_missing`, naming it, and nothing is sent.
- The requests and answers are checked against Mercado Pago's documentation, not against its sandbox.
- MB WAY and Multibanco, which Mercado Pago does not take here, are refused with `payment_method_type_unsupported` before anything is sent: they go through `eQuantic.Payment.Stripe`.

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
