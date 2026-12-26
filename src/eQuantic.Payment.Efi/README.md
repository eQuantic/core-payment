# eQuantic.Payment.Efi

Efí (Gerencianet) for [eQuantic.Payment](https://github.com/eQuantic/core-payment). Typed clients for Efí's Pix and Cobranças APIs and the adapter that speaks eQuantic.Payment's unified model.

## Install

```bash
dotnet add package eQuantic.Payment.Efi
```

## Register

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Efi;

services.AddPayments(payments => payments
    .AddEfi(o =>
    {
        o.ClientId     = configuration["Efi:ClientId"]!;
        o.ClientSecret = configuration["Efi:ClientSecret"]!;
        o.Version      = EfiApiVersion.Pix;
        o.Certificate  = certificate;           // the mTLS client certificate the Pix API requires
        o.PixKey       = configuration["Efi:PixKey"];
    }, asDefault: true));
```

The provider then answers through `IPaymentProvider`, from `IPaymentProviderFactory.Get("efi")` or as
the default, and every response names the version that answered.

Which gateway is the default can be a setting instead of code: `eQuanticPayment:Default` as `efi`, in
`appsettings.json` or in the environment (`eQuanticPayment__Default=efi`), makes it this one. [How the setting
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

## Versions

| Option | In the setting | What it talks to |
|---|---|---|
| `EfiApiVersion.Pix` (default) | `efi@pix` | the Central Bank's Pix API: OAuth2 over an mTLS client certificate, decimal-string amounts |
| `EfiApiVersion.Cobrancas` | `efi@cobrancas` | boleto and cards: OAuth2, centavos |

## Good to know

- `Sandbox = true` points either API at Efí's homologation hosts.
- A card refund goes through the card's own endpoint, whole or in part, and reads `Processing`: Efí confirms it later.
- A cancel Efí took reads `Canceled`, even if the charge cannot be read back at once.
- Credentials Efí refuses come back as a failed response with HTTP status 401. Only `EfiTokenProvider`, called directly, throws for them.
- Cards go by the token Efí's script makes (`Card.Token`). Debit cards, which Efí's API does not take, are refused with `payment_method_type_unsupported`. They used to be charged as credit.
- The requests and answers are checked against Efí's documentation, not against its sandbox.
- MB WAY and Multibanco, which Efí does not take here, are refused with `payment_method_type_unsupported` before anything is sent: they go through `eQuantic.Payment.Stripe`.

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
