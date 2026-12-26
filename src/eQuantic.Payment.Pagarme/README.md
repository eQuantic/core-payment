# eQuantic.Payment.Pagarme

Pagar.me for [eQuantic.Payment](https://github.com/eQuantic/core-payment). A typed client for each Pagar.me API and the adapter that speaks eQuantic.Payment's unified model: Pix, boleto and cards, refunds and customers.

## Install

```bash
dotnet add package eQuantic.Payment.Pagarme
```

## Register

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Pagarme;

builder.Services.AddPayments(payments => payments.AddPagarme());
```

Its options come from the application's configuration, in the `eQuanticPayment:Pagarme` section:

```json
{
  "eQuanticPayment": {
    "Pagarme": { "ApiKey": "sk_...", "Version": "v5" }
  }
}
```

Or from the environment, `eQuanticPayment__Pagarme__ApiKey` for one. The provider then answers through
`IPaymentProvider`, from `IPaymentProviderFactory.Get("pagarme")` or as the default, and every response names the
version that answered. Where there is more than one gateway, `eQuanticPayment:Default` as `pagarme`
(`eQuanticPayment__Default=pagarme`) makes it this one. [How the configuration
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

The options can be written in code instead, and then the section is not read:

```csharp
services.AddPayments(payments => payments
    .AddPagarme(o =>
    {
        o.ApiKey  = configuration["Pagarme:ApiKey"]!;
        o.Version = PagarmeApiVersion.V5;
    }, asDefault: true));
```

## Settings

| Setting | Required | What it is |
|---|---|---|
| `ApiKey` | yes | the secret key: `sk_...` for `v5`, `ak_...` for `v4` |
| `Version` | | `v5`, the default, or `v4` |
| `BaseUrl` | | another address for the API, for a proxy or a mock |

Both versions at once are a list, each with its own key:

```json
"Pagarme": [
  { "Version": "v4", "ApiKey": "ak_..." },
  { "Version": "v5", "ApiKey": "sk_..." }
]
```

With no credentials there, the gateway is left out and the application starts without it. With part of what is required, or
a setting that is misspelt or cannot be used, the application does not start, and the error names each setting by its path.

## Versions

| Option in code | With its name | What it talks to |
|---|---|---|
| `PagarmeApiVersion.V5` (default) | `pagarme@v5` | Core API v5, orders and charges, Basic auth with the secret key |
| `PagarmeApiVersion.V4` | `pagarme@v4` | the legacy API, transactions, the key in the body |

## Good to know

- On v5, a charge needs the customer, or the `CustomerId` of one Pagar.me has: without either it is refused with `payment_data_missing`.
- A refund that worked reads `Refunded`, whole or in part, whether Pagar.me refunded or voided it; `Processing` while it waits.
- A description prints on the card's statement cut to the 13 characters Pagar.me takes; on v5 the whole of it goes on the order's item.
- `CardDetails.Authentication` goes with a card on v5: a result from outside, or the id of an authentication Pagar.me made.
- The requests and answers are checked against Pagar.me's documentation, not against its sandbox.
- MB WAY and Multibanco, which Pagar.me does not take here, are refused with `payment_method_type_unsupported` before anything is sent: they go through `eQuantic.Payment.Stripe`.

## Retries

On v5, a create, a capture, a cancel and a refund carry the request's `IdempotencyKey` in the `Idempotency-Key` header,
as you gave it. Without a key, or with a blank one, none is sent and each call acts anew.

What [Pagar.me documents](https://docs.pagar.me/docs/o-que-%C3%A9) about a key, and what this package does with it:

- **It is kept for 24 hours**, 5 minutes in sandbox. After that the same key makes a new order.
- **A retried charge is answered with the first one.** A payment that was declined keeps its key too, so a retry answers the same refusal: to try again, send a new key. A request refused with 400, or any 500, keeps none.
- **A key reused for something else is answered by Pagar.me with the first order, and no error.** The answer is compared with the request, and refused with `idempotency_key_reused` when it has another amount, payment method, `ReferenceId`, `CustomerId` or customer's e-mail. Nothing else is compared, so give each charge a `ReferenceId`. A capture, a cancel or a refund is refused when the answer is about another charge, or shows less captured or refunded than was asked. So is a key used for two different calls: a cancel or a refund answered with a capture, a charge answered with a capture or a refund.
- **A retry sent while the first request is still running gets 409**, which reads as a failure with the code `idempotency_key_in_use`. Retry in a moment with the same key, never with a new one.

What is not proven: Pagar.me's page speaks of creating orders, and says a key can be used on other endpoints, but its
references of the capture and of the cancel, which is also the refund, do not list the header. It is sent there all the
same. A charge is captured, canceled or refunded whole only once in any case; **a partial refund is what could be paid
twice**, so after a lost answer read the charge at Pagar.me before retrying one. A key reused for a smaller refund of the
same charge is not noticed.

v4 sends no key: a charge or a partial refund retried there can be made twice.

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
