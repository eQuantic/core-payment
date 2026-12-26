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

builder.Services.AddPayments(payments => payments.AddAsaas());
```

Its options come from the application's configuration, in the `eQuanticPayment:Asaas` section:

```json
{
  "eQuanticPayment": {
    "Asaas": { "ApiKey": "$aact_prod_..." }
  }
}
```

Or from the environment, `eQuanticPayment__Asaas__ApiKey` for one. The provider then answers through
`IPaymentProvider`, from `IPaymentProviderFactory.Get("asaas")` or as the default, and every response names the
version that answered. Where there is more than one gateway, `eQuanticPayment:Default` as `asaas`
(`eQuanticPayment__Default=asaas`) makes it this one. [How the configuration
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

The options can be written in code instead, and then the section is not read:

```csharp
services.AddPayments(payments => payments
    .AddAsaas(o =>
    {
        o.ApiKey = configuration["Asaas:ApiKey"]!;
    }, asDefault: true));
```

## Settings

| Setting | Required | What it is |
|---|---|---|
| `ApiKey` | yes | the API key: `$aact_prod_...`, or `$aact_hmlg_...` for the sandbox. In a shell, give it between single quotes: a `$` starts a variable there |
| `Version` | | `v3`, the only one |
| `BaseUrl` | | another address for the API: `https://api-sandbox.asaas.com/v3/` for the sandbox |

With no credentials there, the gateway is left out and the application starts without it. With part of what is required, or
a setting that is misspelt or cannot be used, the application does not start, and the error names each setting by its path.

## Versions

| Option in code | With its name | What it talks to |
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
