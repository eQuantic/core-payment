# eQuantic.Payment.Adyen

Adyen for [eQuantic.Payment](https://github.com/eQuantic/core-payment). A typed client for Adyen's Checkout API and the adapter that speaks eQuantic.Payment's unified model: payments, their modifications and refunds.

## Install

```bash
dotnet add package eQuantic.Payment.Adyen
```

## Register

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Adyen;

builder.Services.AddPayments(payments => payments.AddAdyen());
```

Its options come from the application's configuration, in the `eQuanticPayment:Adyen` section:

```json
{
  "eQuanticPayment": {
    "Adyen": {
      "ApiKey": "...",
      "MerchantAccount": "YourCompanyECOM",
      "BaseUrl": "https://{PREFIX}-checkout-live.adyenpayments.com/checkout/"
    }
  }
}
```

Or from the environment, `eQuanticPayment__Adyen__ApiKey` for one. The provider then answers through
`IPaymentProvider`, from `IPaymentProviderFactory.Get("adyen")` or as the default, and every response names the
version that answered. Where there is more than one gateway, `eQuanticPayment:Default` as `adyen`
(`eQuanticPayment__Default=adyen`) makes it this one. [How the configuration
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

The options can be written in code instead, and then the section is not read:

```csharp
services.AddPayments(payments => payments
    .AddAdyen(o =>
    {
        o.ApiKey          = configuration["Adyen:ApiKey"]!;
        o.MerchantAccount = configuration["Adyen:MerchantAccount"]!;
    }, asDefault: true));
```

## Settings

| Setting | Required | What it is |
|---|---|---|
| `ApiKey` | yes | the API key, one for each environment of Adyen's |
| `MerchantAccount` | yes | the merchant account the payments go to |
| `Version` | | `v71`, the only one |
| `BaseUrl` | | the address of the environment, with the live one's prefix; Adyen's test environment by default |

`MerchantAccount` is no credential: given alone, in the settings of every environment, it asks for no key.

With no credentials there, the gateway is left out and the application starts without it. With part of what is required, or
a setting that is misspelt or cannot be used, the application does not start, and the error names each setting by its path.

## Versions

| Option in code | With its name | What it talks to |
|---|---|---|
| `AdyenApiVersion.V71` (default) | `adyen@v71` | Checkout API `/v71`, minor units, `X-API-Key` and the merchant account |

## Good to know

- Capture, cancel and refund answer `received`; their final state arrives by webhook. A refusal is HTTP 200 with `resultCode: Refused`.
- The default host is Adyen's test environment; set `BaseUrl` for live.
- Every POST carries `Idempotency-Key`: the request's `IdempotencyKey` (at most 64 characters), or a fresh key when it has none. Without a `ReferenceId`, the payment's `reference` is the idempotency key, so a retry sends the same one.
- A refund with no amount reverses the payment, whole; one with an amount refunds that amount. A capture needs its amount, which Adyen requires: without one it is refused with `payment_data_missing`.
- `ReturnUrl` is where the shopper comes back to after a redirect. Adyen requires one on every payment, so a charge without it goes with a stand-in, which a Pix, a boleto or a card approved at once never uses. `CustomerIpAddress` goes as `shopperIP`.
- The requests and answers are checked against Adyen's documentation, not against its sandbox.
- MB WAY and Multibanco, which Adyen takes but this package does not model yet, are refused with `payment_method_type_unsupported` before anything is sent: they go through `eQuantic.Payment.Stripe`.

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
