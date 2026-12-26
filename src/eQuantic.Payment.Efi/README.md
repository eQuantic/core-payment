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

builder.Services.AddPayments(payments => payments.AddEfi());
```

Its options come from the application's configuration, in the `eQuanticPayment:Efi` section:

```json
{
  "eQuanticPayment": {
    "Efi": {
      "ClientId": "Client_Id_...",
      "ClientSecret": "Client_Secret_...",
      "PixKey": "...",
      "Certificate": { "Path": "/run/secrets/efi.p12" }
    }
  }
}
```

Or from the environment, `eQuanticPayment__Efi__ClientSecret` for one. The provider then answers through
`IPaymentProvider`, from `IPaymentProviderFactory.Get("efi")` or as the default, and every response names the
version that answered. Where there is more than one gateway, `eQuanticPayment:Default` as `efi`
(`eQuanticPayment__Default=efi`) makes it this one. [How the configuration
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

The options can be written in code instead, and then the section is not read:

```csharp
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

## Settings

| Setting | Required | What it is |
|---|---|---|
| `ClientId` | yes | the application's id at Efí |
| `ClientSecret` | yes | its secret |
| `Version` | | `pix`, the default, or `cobrancas` |
| `Sandbox` | | `true` for Efí's homologation hosts |
| `BaseUrl` | | another address for the API, for a proxy or a mock |
| `PixKey` | for `pix` | the key that receives the payments |
| `Certificate:Path` | for `pix`, or `Certificate:Base64` | the certificate's file, the `.p12` Efí gives. Prefer an absolute path: a relative one starts at the folder the process runs in |
| `Certificate:Base64` | for `pix`, or `Certificate:Path` | the content of that file as Base64 text, for an environment with no file to mount |
| `Certificate:Password` | | the certificate's password. The one Efí gives has none |

The Pix API takes no connection without the certificate, so one that is missing, cannot be read, has another password or
lacks its private key stops the application as it starts. `base64 -i efi.p12` prints the text for `Certificate:Base64`.
The Cobranças API uses no certificate.

Both APIs at once are a list, each item with all its settings:

```json
"Efi": [
  {
    "Version": "pix", "ClientId": "...", "ClientSecret": "...", "PixKey": "...",
    "Certificate": { "Path": "/run/secrets/efi.p12" }
  },
  { "Version": "cobrancas", "ClientId": "...", "ClientSecret": "..." }
]
```

With no credentials there, the gateway is left out and the application starts without it. With part of what is required, or
a setting that is misspelt or cannot be used, the application does not start, and the error names each setting by its path.

## Versions

| Option in code | With its name | What it talks to |
|---|---|---|
| `EfiApiVersion.Pix` (default) | `efi@pix` | the Central Bank's Pix API: OAuth2 over an mTLS client certificate, decimal-string amounts |
| `EfiApiVersion.Cobrancas` | `efi@cobrancas` | boleto and cards: OAuth2, centavos |

## Good to know

- `Sandbox = true` points either API at Efí's homologation hosts.
- On the Pix API, a charge's `txid` and a refund's id come from the request's `IdempotencyKey`, and Efí takes each id once. A retry under the same key is answered with the charge or the refund the first try made, in its current status, and makes no other. Without a key, each call has a random id and makes a new one.
- A key reused with other parameters is refused with `idempotency_key_reused`: another amount, expiry, payer or description for a charge, another amount for a refund. Efí never receives `ReferenceId` or `Metadata`, so those are not compared.
- A refund's id is unique per payment, so a key that refunded one charge and is sent to refund another can make a second refund. Use one key per operation.
- When Efí says an id is used and does not find it, the failure carries Efí's own code (`txid_duplicado`, `devolucao_id_duplicado`): the first try may not be readable yet. Retry with the same key, never with a new one.
- A key keeps its first answer for good, even a charge that expired or a refund the bank refused (`Failed`). To try again, send a new key.
- A retry reads what the first try made, so the application at Efí needs the scopes `cob.read` and `pix.read` beside `cob.write` and `pix.write`. A retried charge has its copy-and-paste code, and its QR code image only when Efí's read names the charge's location.
- The Cobranças API sends no key: a boleto, a card charge or a card refund retried there is made again.
- A card refund goes through the card's own endpoint, whole or in part, and reads `Processing`: Efí confirms it later.
- A cancel Efí took reads `Canceled`, even if the charge cannot be read back at once.
- Credentials Efí refuses come back as a failed response with HTTP status 401. Only `EfiTokenProvider`, called directly, throws for them.
- Cards go by the token Efí's script makes (`Card.Token`). Debit cards, which Efí's API does not take, are refused with `payment_method_type_unsupported`. They used to be charged as credit.
- The requests and answers are checked against Efí's documentation, not against its sandbox.
- MB WAY and Multibanco, which Efí does not take here, are refused with `payment_method_type_unsupported` before anything is sent: they go through `eQuantic.Payment.Stripe`.

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
