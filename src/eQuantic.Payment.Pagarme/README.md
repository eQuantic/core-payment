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

services.AddPayments(payments => payments
    .AddPagarme(o =>
    {
        o.ApiKey  = configuration["Pagarme:ApiKey"]!;
        o.Version = PagarmeApiVersion.V5;
    }, asDefault: true));
```

The provider then answers through `IPaymentProvider`, from `IPaymentProviderFactory.Get("pagarme")` or as
the default, and every response names the version that answered.

Which gateway is the default can be a setting instead of code: `eQuanticPayment:Default` as `pagarme`, in
`appsettings.json` or in the environment (`eQuanticPayment__Default=pagarme`), makes it this one. [How the setting
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

## Versions

| Option | In the setting | What it talks to |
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

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
