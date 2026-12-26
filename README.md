# eQuantic.Payment

Unified payment-gateway abstraction for the Brazilian market, and Portugal's MB WAY and Multibanco through Stripe, on **.NET 10**.

Each gateway has its own client package (`eQuantic.Payment.Pagarme`, `eQuantic.Payment.Stripe`, …), **structured by API version** — because `x.x` behaves one way and `x.y` another. On top of them all, the `eQuantic.Payment` package exposes **a single output**: the same request, the same response, always carrying `provider` + `version`.

```
┌─────────────────────────────────────────────────────────────┐
│  Your application  →  IPaymentProviderFactory / IPaymentProvider │  ← single contract
└─────────────────────────────────────────────────────────────┘
              │ eQuantic.Payment (core: models + DI + factory)
   ┌──────────┴──────────────────────────────────────────────┐
   ▼                                                           ▼
 8 provider packages, each structured by version:      adapters → unified
   Pagar.me (v4/v5)   ·  Stripe (dated Stripe-Version)         PaymentResponse<T>
   Mercado Pago (payments/orders)  ·  PagSeguro (orders)
   Cielo (3.0)  ·  Adyen (v71)  ·  Efí (pix/cobrancas)  ·  Asaas (v3)
```

## Packages

Each package ships on NuGet with its own README and the eQuantic icon:

| Package | What it holds |
|---|---|
| `eQuantic.Payment` | the contracts, the unified model, the factory and the registration |
| `eQuantic.Payment.Stripe` | Stripe |
| `eQuantic.Payment.Pagarme` | Pagar.me |
| `eQuantic.Payment.MercadoPago` | Mercado Pago |
| `eQuantic.Payment.PagSeguro` | PagSeguro / PagBank |
| `eQuantic.Payment.Cielo` | Cielo |
| `eQuantic.Payment.Adyen` | Adyen |
| `eQuantic.Payment.Asaas` | Asaas |
| `eQuantic.Payment.Efi` | Efí (Gerencianet) |

```bash
dotnet add package eQuantic.Payment.Stripe
```

## Building and releasing

CI runs on GitHub Actions for every pull request to `main` and every push to it
(`.github/workflows/ci.yml`): the build with warnings as errors, the tests, and a pack that checks every
package carries its README and the icon. Beside them, `openspec` checks that the repository still points at
the central OpenSpec store and plans nothing of its own (`scripts/check-openspec.sh`), and `session-start`
runs the session-start hook the way a fresh cloud container would (`scripts/check-session-start.sh`). A
pull request's branch, title and body are checked against the working agreement
(`.github/workflows/pull-request.yml`, `scripts/check-pull-request.sh`).

A merge is a release. Every push to `main` builds and tests again, then semantic-release reads the commit
messages since the last tag (`.github/workflows/release.yml`, `release.config.mjs`): `✨ feat` is a minor,
`🐛 fix` and `⚡ perf` a patch, a `!` or a `BREAKING CHANGE` a major, and anything else releases nothing.
When there is a release, it writes `CHANGELOG.md`, tags `vX.Y.Z`, pushes every package with its symbols to
nuget.org, creates the GitHub release, and commits the version back to `Directory.Build.props` with
`[skip ci]`. A push to a `preview` branch releases `X.Y.Z-preview.N`.

nuget.org is reached through [Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing),
with no stored key: the job's GitHub OIDC token is exchanged for a key that lives one hour, under the
policy on nuget.org for owner `eQuantic`, repository `core-payment`, workflow `release.yml`, environment
`nuget` and packages `eQuantic.Payment*`. The organization's `NUGET_USER` secret names the nuget.org
profile that created the policy. The login runs before semantic-release, so a login that fails stops the
run before anything is tagged. Run by hand with a tag (`gh workflow run release.yml -f tag=vX.Y.Z`), the
workflow publishes a tag already cut whose packages never reached nuget.org, and creates its GitHub
release if it has none.

## Solution layout

```
src/
├── eQuantic.Payment/                 # Core: contracts, unified models, factory, DI
│   ├── Abstractions/                 # IPaymentProvider, IChargeOperations, IRefundOperations,
│   │                                 #   ICustomerOperations, IPaymentMethodOperations,
│   │                                 #   INotificationOperations, IPaymentProviderFactory
│   ├── Models/                       # Money, PaymentStatus, PaymentMethodType, ProviderInfo,
│   │   ├── Requests/                 #   CreateChargeRequest, CaptureRequest, CancelRequest, RefundRequest,
│   │   │                             #   CustomerRequest, AddressRequest, PaymentMethodSetupRequest
│   │   └── Results/                  #   Charge, Customer, Refund (+ Pix/Boleto/Multibanco/Card outputs),
│   │                                 #   PaymentMethodSetup, SavedPaymentMethod
│   ├── Http/                         # PaymentHttpClientBase, ApiResult<T>
│   └── DependencyInjection/          # AddPayments(...), PaymentBuilder, PaymentRegistry, factory,
│                                     #   the eQuanticPayment settings and each gateway's (ProviderSettings)
│
├── eQuantic.Payment.Pagarme/         # Pagar.me client
│   ├── V4/                           # Legacy API (transactions) — https://api.pagar.me/1
│   │   ├── Models/                   #   faithful wire DTOs
│   │   └── Mapping/                  #   eQuantic.Mapper IMapper<,> implementations
│   ├── V5/                           # Core API v5 (orders/charges) — https://api.pagar.me/core/v5
│   │   ├── Models/                   #   faithful wire DTOs
│   │   └── Mapping/                  #   eQuantic.Mapper IMapper<,> implementations
│   └── PagarmeServiceCollectionExtensions.cs   # AddPagarme(...)
│
├── eQuantic.Payment.Stripe/          # Stripe client
│   ├── V1/                           # REST v1 (PaymentIntents) — cards, PIX, boleto, MB WAY, Multibanco
│   │   ├── Models/                   #   faithful wire DTOs (+ expandable converter)
│   │   └── Mapping/                  #   eQuantic.Mapper IMapper<,> implementations
│   └── StripeServiceCollectionExtensions.cs    # AddStripe(...)
│
├── eQuantic.Payment.MercadoPago/     # Mercado Pago client
│   ├── Payments/                     # Payments API (/v1/payments) — flat, numeric ids, decimal amounts
│   │   ├── Models/ + Mapping/
│   ├── Orders/                       # Orders API (/v1/orders) — nested, string ids, string amounts
│   │   ├── Models/ + Mapping/
│   ├── Customers/                    # shared /v1/customers (both API versions)
│   └── MercadoPagoServiceCollectionExtensions.cs   # AddMercadoPago(...)
│
├── eQuantic.Payment.PagSeguro/       # PagSeguro/PagBank — Orders/Charges API (Orders/ folder)
├── eQuantic.Payment.Cielo/           # Cielo — E-commerce API 3.0 (V3/ folder, PascalCase JSON, 2 hosts)
├── eQuantic.Payment.Adyen/           # Adyen — Checkout API (V71/ folder, async modifications)
├── eQuantic.Payment.Asaas/           # Asaas — API v3 (V3/ folder, decimal money, real customers)
└── eQuantic.Payment.Efi/             # Efí/Gerencianet — Pix API (mTLS) + Cobranças API (Pix/ + Cobrancas/)
```

Every provider package follows the same internal layout as MercadoPago (`Models/` faithful DTOs, `Mapping/` eQuantic.Mapper `IMapper<,>` classes, client, operations, provider adapter, `Add<Name>` DI extension).

Each provider version has its own **typed client** (speaking that version's native wire format) and **adapters** that translate to the unified model. Switching version does not change a single line of the code that consumes `IPaymentProvider`.

## How versioning is modeled per provider

| Provider | Version axis | How versions differ |
|----------|--------------|---------------------|
| **Pagar.me** | `V4` / `V5` (enum) | Different URLs and resources: v4 is *transaction-based* (`/transactions`, auth via `api_key` in the body); v5 is *order/charge-based* (`/orders` + `/charges`, Basic auth with a secret key) and gets the caller's `IdempotencyKey`, whose answer is compared with the request because Pagar.me does not compare them. |
| **Stripe** | dated `Stripe-Version` (`2024-06-20`, `2025-04-30.basil`, `2026-09-30.endive`, `2026-12-16.endive`) | Same REST `v1`, but the version pinned in the header changes the response shape, and at Endive the field an intent names its payment method types in. Sent as form-urlencoded, Bearer auth. |
| **Mercado Pago** | `Payments` / `Orders` (enum) | Two parallel APIs: `Payments` (`/v1/payments`) is flat with numeric ids and **decimal** amounts; `Orders` (`/v1/orders`) is the newer unified model with string ids, **string** amounts and a different status vocabulary. Bearer auth + `X-Idempotency-Key`. |
| **PagSeguro / PagBank** | `Orders` (enum) | Modern Orders/Charges API (`/orders` + `/charges`), centavos, Bearer auth. Every method goes in `charges[]`, PIX included; refund = cancel with amount. (Legacy XML API is a separate axis, not modeled.) |
| **Cielo** | `3.0` (enum `V3`) | E-commerce API 3.0, **PascalCase** JSON, centavos, dual-header auth (`MerchantId`/`MerchantKey`), **two hosts** (transactional for POST/PUT, query for GET). Numeric status codes. |
| **Adyen** | dated path `v71` (enum) | Checkout API `/v71/payments`; minor-unit amounts; `X-API-Key` + `merchantAccount`. Async modifications (capture/cancel/refund return `received`, final state via webhook); a refusal is HTTP 200 with `resultCode: Refused`. |
| **Efí / Gerencianet** | `Pix` / `Cobrancas` (enum) | Two disjoint APIs as versions: `pix` (Central Bank Pix, decimal-string money, **OAuth2 + mTLS certificate**) handles PIX; `cobrancas` (centavos, OAuth2) handles boleto + card. Pix has no idempotency header, so the caller's `IdempotencyKey` makes the charge's `txid` and the refund's id, which Efí takes once. |
| **Asaas** | `v3` (enum) | API v3, **decimal** money, `access_token` header. Standalone customers (`/customers`); a charge first creates the customer, then the payment; PIX QR and boleto line are fetched via follow-up GETs. |

The version identifier always appears in the output (`response.Provider.Version`) and in the registration key (`pagarme@v5`, `stripe@2025-04-30.basil`, `mercadopago@payments`).

> **Amounts:** the unified `Money` is in the currency's smallest unit (centavos, cents), BRL unless told otherwise (`Money.Brl`, `Money.Eur`), but each adapter converts to the gateway's format — Pagar.me/Stripe use centavos, **Mercado Pago uses decimal reais** (Payments API) or **decimal strings** (Orders API). **Cards on Mercado Pago** require `Card.Brand` (used as the MP `payment_method_id`, e.g. `visa`/`debvisa`); Pagar.me and Stripe infer the brand from the token/PAN.

## Faithful wire models (Anti-Corruption Layer)

Each provider version has **wire DTOs that mirror the real API response 1:1** (`V5/Models`, `V4/Models`, `V1/Models`), transcribed from the official documentation — including fields we do not consume yet. Only afterward do the mappers convert those faithful DTOs into the unified model. This isolates gateway changes and prevents a misread field from becoming a silent bug.

Rules this layer follows (validated against the official docs):
- **Never** model partially "from memory". Example: Stripe removed the `charges` array in API version `2022-11-15` — the correct field is `latest_charge` (an expandable id), which requires `expand[]=latest_charge`. Modeling `charges[]` would leave card data always null.
- Serialization uses `SnakeCaseLower`; only digit-suffixed keys (`line_1`/`line_2`) need an explicit `[JsonPropertyName]`.
- Status enums map with an `Unknown` catch-all — a new gateway value never breaks deserialization.
- What a reference types as text in one place and as a number in another is read either way (`GatewayJson`), so a charge the gateway created is never lost to an exception.
- The raw body is always preserved in `PaymentResponse.RawResponse` for auditing, less what acts on the gateway: Stripe's client secrets read `[redacted]` there.

> **Stripe boleto** requires `billing_details` with a full address — that is why `CustomerRequest.Address` is required in that case. Stripe boleto expiry is in days (`expires_after_days`, 0–60), not a timestamp.
>
> **Stripe MB WAY and Multibanco** are EUR only (`Money.Eur`), from 0.50 EUR to 5,000 EUR (MB WAY) or 99,999 EUR (Multibanco). MB WAY sends `billing_details[phone]` from `CreateChargeRequest.MbWay.PhoneNumber`, which the core writes in international form for any gateway (`MbWayDetails.InternationalPhoneNumber`); Multibanco sends `billing_details[email]` from `Customer.Email`, and its voucher comes from `next_action.multibanco_display_details`, or from the latest charge's `payment_method_details.multibanco` once paid.

## Mapping (eQuantic.Mapper)

All mapping goes through [eQuantic.Mapper](https://www.nuget.org/packages/eQuantic.Mapper/). Each provider ships `IMapper<TSource, TDestination>` implementations under its `Mapping/` folder, registered via `AddMappers(...)` and resolved through `IMapperFactory`. The operations classes never map by hand — they resolve the mapper from the factory and call `Map(...)`.

This covers both directions:
- **Response → unified model**: e.g. `V5ChargeMapper : IMapper<V5ChargeResponse, Charge>`, `StripeChargeMapper : IMapper<StripePaymentIntent, Charge>`.
- **Unified request → provider wire**: Pagar.me maps to request DTOs (`IMapper<CreateChargeRequest, V5OrderRequest>`); Stripe maps to a form body (`IMapper<CreateChargeRequest, StripeForm>`, where `StripeForm` is the list of urlencoded pairs). The Stripe PaymentIntent form mapper is a **context mapper** (`IMapper<CreateChargeRequest, StripeForm, StripeRequestContext>`) because boleto expiry (`expires_after_days`) needs a reference "today".

Only two things stay outside `IMapper`, because they are not object-to-object mappings: error-envelope parsing (`PagarmeErrorMapper` / `StripeErrorMapper`) and appending a single scalar endpoint parameter (e.g. Stripe capture's `amount_to_capture`).

## Installation & configuration (DI)

The code says which gateways the application knows:

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Pagarme;
using eQuantic.Payment.Stripe;                 // and so on, a package each

builder.Services.AddPayments(payments => payments
    .AddPagarme()
    .AddStripe()
    .AddMercadoPago()
    .AddPagSeguro()
    .AddCielo()
    .AddAdyen()
    .AddAsaas()
    .AddEfi());
```

And the configuration says the rest: which one answers, and each one's credentials, version and other options, under the names they have in code. The package finds the `eQuanticPayment` section by itself:

```json
{
  "eQuanticPayment": {
    "Default": "stripe",
    "Stripe": { "ApiKey": "sk_live_...", "Version": "2026-12-16.endive", "WebhookSecret": "whsec_..." },
    "Pagarme": [
      { "Version": "v4", "ApiKey": "ak_..." },
      { "Version": "v5", "ApiKey": "sk_..." }
    ]
  }
}
```

The next section says how that is read.

> **Partial support is explicit.** Not every gateway exposes every operation. Providers with no standalone customer resource (PagSeguro, Cielo, Adyen, Efí) return a clear "unsupported" error from `Customers.*` (via `UnsupportedCustomerOperations`); Asaas and the others implement it. Each Efí/Mercado Pago version only supports the payment methods its API covers (e.g. `efi@pix` rejects boleto/card), and every provider but Stripe refuses MB WAY and Multibanco with `payment_method_type_unsupported` (via `UnsupportedPaymentMethodType`) before sending anything. Asaas and Efí refuse debit cards the same way, instead of charging them as credit, and Asaas and Mercado Pago's Orders API refuse a partial capture with `partial_capture_unsupported`. Efí's Pix API and Pagar.me v5 refuse an `IdempotencyKey` reused with other parameters with `idempotency_key_reused`. These come back as a failed `PaymentResponse` with an explanatory message, never an exception.
>
> **What a gateway requires is named.** A charge that lacks something its gateway requires in every case (the customer's IP address on Asaas, a debit card's 3-D Secure result on Cielo and PagBank, a neighborhood on a boleto) comes back with `payment_data_missing` and the part to fill in, before anything is sent. The [core package's README](src/eQuantic.Payment/README.md#what-each-gateway-needs) lists it by gateway.
>
> **Efí Pix requires mTLS:** give it the certificate of your Efí account, as the `Path` of its `.p12` or as the `Base64` text of its content, and the `PixKey`; every connection to the Pix API presents that certificate.

`AddPagarme`/`AddStripe` also register their `eQuantic.Mapper` mappers, so no extra `AddMappers()` call is needed. You can register **the same provider in multiple versions** at once — each becomes an independent `name@version` entry.

## Choosing the gateway by configuration

With the gateways registered, everything else is a setting, from anywhere .NET reads its configuration: a settings file, a secret store, or the environment, as `eQuanticPayment__Default=stripe` and `eQuanticPayment__Stripe__ApiKey=sk_...`.

- **`Default` names the gateway that answers**, by name, or by name and version: `stripe`, or `stripe@2026-12-16.endive`, the registration key every response carries. A name alone is the version registered last. With no `Default`, it is the one the code marks with `asDefault: true` or, with none marked, the first registered.
- **A gateway with no credentials is left out**, so an environment has the ones its configuration has credentials for, with the same code.
- **What is wrong stops the application at startup**, every error at once: a gateway with part of what it needs, a setting that is misspelt or cannot be used, a default that is not there. Each error names its setting by its full path, and none repeats a value. No other gateway answers in its place.
- **A version is written as the answers name it**, `v5` or `2026-12-16.endive`. Two versions of a gateway are a list, each item with all its options.
- **The options can be written in code**, `AddStripe(o => o.ApiKey = key)`, and there the code wins: the gateway's section is not read, and the log says so.
- **In another section**: `AddPayments(configuration.GetSection("Checkout:Gateways"), payments => ...)`.

A charge stays with the gateway that made it: keep `response.Provider` with its id, and go back to it with `Get(name, version)` after the default moves.

The [core package's README](src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration) has the whole of it: every gateway's name, versions and settings, the errors, programs with no host, and what to check before moving.

## Usage — the output is always the same

```csharp
public class CheckoutService(IPaymentProviderFactory payments)
{
    public async Task<string> ChargePixAsync()
    {
        // Resolve the provider: default (the one the configuration names), by name, or by name + version
        IPaymentProvider provider = payments.GetDefault();
        // = payments.Get("pagarme");
        // = payments.Get("stripe", "2025-04-30.basil");

        var response = await provider.Charges.CreateAsync(new CreateChargeRequest
        {
            Amount      = Money.Brl(150.00m),
            Method      = PaymentMethodType.Pix,
            ReferenceId = "order-42",
            Customer    = new CustomerRequest
            {
                Name = "João Silva", Email = "joao@ex.com", Document = "123.456.789-09",
            },
        });

        // response.Provider  → { Name = "pagarme", Version = "v5" }  (or stripe@..., etc)
        if (!response.Success)
            throw new Exception(response.Error!.Message);

        var charge = response.Data!;
        // charge.Status (unified enum), charge.Pix.QrCode, charge.Pix.QrCodeImageUrl, ...
        return charge.Pix!.QrCode!;
    }
}
```

The same code works for **card** (`PaymentMethodType.CreditCard` + `Card`), **boleto** (`PaymentMethodType.Boleto` + `Boleto`) and **PIX**, on any provider/version. Only the configuration changes.

A refund reads `Refunded` once the customer has the money back, whole or in part, refunded or voided, on every gateway, and `Processing` while it is under way: `Paid` and `PartiallyRefunded` describe a charge, never a refund.

Portugal's two methods go through the same call, in euros. Stripe takes both; every other provider answers `payment_method_type_unsupported`:

```csharp
// MB WAY: the customer approves it in the MB WAY app; the charge stays Pending until they do.
await provider.Charges.CreateAsync(new CreateChargeRequest
{
    Amount = Money.Eur(25.00m),
    Method = PaymentMethodType.MbWay,
    MbWay  = new MbWayDetails { PhoneNumber = "912 345 678" },   // sent as +351912345678
    ReferenceId = "order-42",
});

// Multibanco: the customer pays the voucher at an ATM or in online banking.
var voucher = (await provider.Charges.CreateAsync(new CreateChargeRequest
{
    Amount   = Money.Eur(99.00m),
    Method   = PaymentMethodType.Multibanco,
    Customer = new CustomerRequest { Name = "Joana Silva", Email = "joana@example.com" },
})).Data!.Multibanco!;  // Entity, Reference, ExpiresAt, HostedUrl
```

Both settle later: a verified notification about the payment carries the charge (`PaymentNotification.Charge`), with its status, method and reference id.

On Stripe, a card charge can also be confirmed in the customer's browser, with Stripe.js and the Payment Element (a card, Apple Pay or Google Pay), so no card data reaches the server. Leave `Card` out, with the customer present, and the charge comes back `Pending` with the PaymentIntent's client secret for that page:

```csharp
var clientSecret = (await provider.Charges.CreateAsync(new CreateChargeRequest
{
    Amount      = Money.Eur(49.90m),
    Method      = PaymentMethodType.CreditCard,   // no Card: the Payment Element collects it
    ReferenceId = "order-44",
})).Data!.ClientSecret;  // to stripe.elements({ clientSecret }) and stripe.confirmPayment(...), never to a log
```

The outcome arrives as `payment_intent.succeeded` or `payment_intent.payment_failed`, each carrying the charge. The client secret is on that result only: no charge read again or carried by an event has it, and every Stripe `RawResponse` has it redacted.

### Available operations (`IPaymentProvider`)

- `Charges.CreateAsync` / `GetAsync` / `CaptureAsync` / `CancelAsync`
- `Refunds.CreateAsync`
- `Customers.CreateAsync` / `GetAsync`

They all return `PaymentResponse<T>` with `Provider`, `Success`, `Data`, `Error` and `RawResponse` (the raw provider body, preserved for auditing).

## Adding a new provider

1. **Consult the official API documentation** and transcribe the faithful schemas (request + response) into DTOs under `Models/` — 1:1, before any mapping.
2. Create `eQuantic.Payment.<Name>` referencing `eQuantic.Payment` and `eQuantic.Mapper`.
3. For each API version: a typed client (deriving from `PaymentHttpClientBase`), `IMapper<,>` mappers (wire DTO ↔ unified model) under `Mapping/`, and an adapter implementing `IPaymentProvider`.
4. Expose two `Add<Name>` extensions of `PaymentBuilder`, which register the `HttpClient` and call `AddMappers(o => o.FromAssembly(...))`: one takes the options in code and calls `builder.AddProvider(info, factory)`, and one takes none and calls `builder.AddConfiguredProvider(...)`, which reads every option from the gateway's section. What sets the client up, its address and its headers, is shared by the two.
5. Add its name, versions and settings to the tables in the core package's README and to its own (`GatewayNamesInTheDocsTests` and `GatewaySettingsInTheDocsTests` hold both), and its options to `ConfiguredOptionsTests`, which sends the same request from the code and from the configuration.
6. Add its entry to the contract suite (`tests/eQuantic.Payment.Tests/Contract/Gateways.cs`), answering with the bodies its reference shows (`Answers/<gateway>/`, each naming its page). The suite runs the same developer's code on every provider and version, and fails while one has no entry.

## Build & tests

```bash
dotnet build          # net10.0, nullable + warnings-as-errors
dotnet test           # the contract on every gateway, the providers, the mappers, the factory and its settings, the Workflow guard
```

`dotnet test` needs Docker: the Stripe provider's requests are checked against Stripe's schema for
each Endive version, in stripe-mock containers. With `STRIPE_SECRET_KEY` set to a test-mode key (`sk_test_…`), the same requests also
go to Stripe's test mode; without one, those tests are skipped. The other gateways are checked against the
answers their references show, not against their sandboxes.

## Contributing

How a change reaches `main` (the `<type>/<slug>` branch, the `emoji type: description` commits, the issue on
the board, the pull request, GitHub Copilot's review, the squash merge) is the `## Workflow` section of
[`CLAUDE.md`](CLAUDE.md), the same text in [`AGENTS.md`](AGENTS.md). The history is
[`docs/LEDGER.md`](docs/LEDGER.md), one line per event.
What a developer using the packages can observe is documented on [equantic.tech](https://equantic.tech) too, which
the same section covers.

The specs and the changes are planned in [eQuantic/equantic-specs](https://github.com/eQuantic/equantic-specs),
the central OpenSpec store, as the `core` workstream: `openspec/config.yaml` here only points there. The
OpenSpec CLI is pinned in `tools/openspec`; with the store cloned beside this repository and registered
(`openspec store register ../equantic-specs`), `/opsx:propose` and `/opsx:apply <change>` run here act on it.
