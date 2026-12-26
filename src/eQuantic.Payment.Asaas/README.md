# eQuantic.Payment.Asaas

Asaas for [eQuantic.Payment](https://github.com/eQuantic/core-payment). A typed client for Asaas's API v3 and the adapter that speaks eQuantic.Payment's unified model: Pix, boleto and cards, refunds and customers.

## Install

```bash
dotnet add package eQuantic.Payment.Asaas
```

## Register

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Asaas;

services.AddPayments(payments => payments
    .AddAsaas(o =>
    {
        o.ApiKey = configuration["Asaas:ApiKey"]!;
    }, asDefault: true));
```

The provider then answers through `IPaymentProvider`, from `IPaymentProviderFactory.Get("asaas")` or as
the default, and every response names the version that answered.

Which gateway is the default can be a setting instead of code: `eQuanticPayment:Default` as `asaas`, in
`appsettings.json` or in the environment (`eQuanticPayment__Default=asaas`), makes it this one. [How the setting
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

## Versions

| Option | In the setting | What it talks to |
|---|---|---|
| `AsaasApiVersion.V3` (default) | `asaas@v3` | API v3, decimal amounts, the `access_token` header |

## Good to know

- A charge creates its customer first, then the payment; the Pix QR code and the boleto's line are fetched right after.
- A card charged by its number needs the customer's IP address (`CustomerIpAddress`), document, phone and address, which Asaas requires. A charge with none of them comes back with `payment_data_missing`, naming what to fill in, and nothing is sent. The older `remoteIp` metadata key still works. A stored card (`Card.Token`) goes without them.
- A charge for a customer Asaas already has takes its id in `CustomerId`, and no customer is created.
- A refund's status is the refund's, not the payment's: `Processing` until Asaas says it is done.
- Asaas captures the whole amount authorized: a capture for any other is refused with `partial_capture_unsupported`.
- Debit cards, which Asaas's API does not take, are refused with `payment_method_type_unsupported`. They used to be charged as credit.
- The requests and answers are checked against Asaas's documentation, not against its sandbox.
- MB WAY and Multibanco, which Asaas does not take here, are refused with `payment_method_type_unsupported` before anything is sent: they go through `eQuantic.Payment.Stripe`.

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
