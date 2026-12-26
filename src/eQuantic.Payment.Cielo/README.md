# eQuantic.Payment.Cielo

Cielo for [eQuantic.Payment](https://github.com/eQuantic/core-payment). A typed client for Cielo's E-commerce API 3.0 and the adapter that speaks eQuantic.Payment's unified model: cards, Pix and boleto, and refunds.

## Install

```bash
dotnet add package eQuantic.Payment.Cielo
```

## Register

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Cielo;

builder.Services.AddPayments(payments => payments.AddCielo());
```

Its options come from the application's configuration, in the `eQuanticPayment:Cielo` section:

```json
{
  "eQuanticPayment": {
    "Cielo": { "MerchantId": "...", "MerchantKey": "...", "BoletoProvider": "Bradesco2" }
  }
}
```

Or from the environment, `eQuanticPayment__Cielo__MerchantKey` for one. The provider then answers through
`IPaymentProvider`, from `IPaymentProviderFactory.Get("cielo")` or as the default, and every response names the
version that answered. Where there is more than one gateway, `eQuanticPayment:Default` as `cielo`
(`eQuanticPayment__Default=cielo`) makes it this one. [How the configuration
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

The options can be written in code instead, and then the section is not read:

```csharp
services.AddPayments(payments => payments
    .AddCielo(o =>
    {
        o.MerchantId  = configuration["Cielo:MerchantId"]!;
        o.MerchantKey = configuration["Cielo:MerchantKey"]!;
        o.BoletoProvider = "Bradesco2";         // the bank of your boletos; only to issue them
    }, asDefault: true));
```

## Settings

| Setting | Required | What it is |
|---|---|---|
| `MerchantId` | yes | the store's identifier at Cielo |
| `MerchantKey` | yes | the store's key |
| `Version` | | `3.0`, the only one |
| `BaseUrl` | | another address for creating, capturing and canceling: `https://apisandbox.cieloecommerce.cielo.com.br/` for the sandbox |
| `QueryBaseUrl` | | another address for reading: `https://apiquerysandbox.cieloecommerce.cielo.com.br/` for the sandbox. Set the two together |
| `BoletoProvider` | | the bank that issues the store's boletos, `Bradesco2` or `BancoDoBrasil3`; without it, a boleto is refused |

With no credentials there, the gateway is left out and the application starts without it. With part of what is required, or
a setting that is misspelt or cannot be used, the application does not start, and the error names each setting by its path.

## Versions

| Option in code | With its name | What it talks to |
|---|---|---|
| `CieloApiVersion.V3` (default) | `cielo@3.0` | E-commerce API 3.0: PascalCase JSON, centavos, a transactional host for writes and a query host for reads |

## Good to know

- Pix goes through `Cielo2`, the integration Cielo has required of new merchants since 2025-09-01 and the only one that takes an expiry. A merchant still on the older one asks Cielo to move it. In the sandbox it goes to Cielo's simulator.
- A Pix refund is scheduled by Cielo, so it reads `Processing`; a sale voided the same day and one refunded later both read `Refunded`, with Cielo's own status in `ProviderStatus`.
- A boleto needs the bank it is issued through (`BoletoProvider`, the value Cielo gives for the contract with that bank) and the payer's address with its neighborhood.
- Cards need `CardDetails.Brand`. A debit card needs `CardDetails.Authentication` too, the result of its 3-D Secure authentication, which Cielo requires of every debit charge.
- What is missing is answered with `payment_data_missing`, naming it, and nothing is sent.
- The requests and answers are checked against Cielo's documentation, not against its sandbox.
- MB WAY and Multibanco, which Cielo does not take here, are refused with `payment_method_type_unsupported` before anything is sent: they go through `eQuantic.Payment.Stripe`.

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
