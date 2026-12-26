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

builder.Services.AddPayments(payments => payments.AddMercadoPago());
```

Its options come from the application's configuration, in the `eQuanticPayment:MercadoPago` section:

```json
{
  "eQuanticPayment": {
    "MercadoPago": { "AccessToken": "APP_USR-...", "Version": "payments" }
  }
}
```

Or from the environment, `eQuanticPayment__MercadoPago__AccessToken` for one. The provider then answers through
`IPaymentProvider`, from `IPaymentProviderFactory.Get("mercadopago")` or as the default, and every response names the
version that answered. Where there is more than one gateway, `eQuanticPayment:Default` as `mercadopago`
(`eQuanticPayment__Default=mercadopago`) makes it this one. [How the configuration
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

The options can be written in code instead, and then the section is not read:

```csharp
services.AddPayments(payments => payments
    .AddMercadoPago(o =>
    {
        o.AccessToken = configuration["MercadoPago:AccessToken"]!;
        o.Version     = MercadoPagoApiVersion.Payments;
    }, asDefault: true));
```

## Settings

| Setting | Required | What it is |
|---|---|---|
| `AccessToken` | yes | the access token: `APP_USR-...`, or `TEST-...` for tests |
| `Version` | | `payments`, the default, or `orders` |
| `BaseUrl` | | another address for the API, for a proxy or a mock |

Both APIs at once are a list, each item with all its settings, the token included.

With no credentials there, the gateway is left out and the application starts without it. With part of what is required, or
a setting that is misspelt or cannot be used, the application does not start, and the error names each setting by its path.

## Versions

| Option in code | With its name | What it talks to |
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
