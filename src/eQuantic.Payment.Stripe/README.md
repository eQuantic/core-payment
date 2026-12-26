# eQuantic.Payment.Stripe

Stripe for [eQuantic.Payment](https://github.com/eQuantic/core-payment). A typed client for Stripe's REST API `v1`, pinned to a dated `Stripe-Version`, and the adapter that speaks eQuantic.Payment's unified model: cards (confirmed in the customer's browser, or charged from a token or a saved card), Pix, boleto, MB WAY and Multibanco through PaymentIntents, refunds and customers.

## Install

```bash
dotnet add package eQuantic.Payment.Stripe
```

## Register

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Stripe;

builder.Services.AddPayments(payments => payments.AddStripe());
```

Its options come from the application's configuration, in the `eQuanticPayment:Stripe` section:

```json
{
  "eQuanticPayment": {
    "Stripe": { "ApiKey": "sk_live_...", "Version": "2026-12-16.endive", "WebhookSecret": "whsec_..." }
  }
}
```

Or from the environment, `eQuanticPayment__Stripe__ApiKey` for one. The provider then answers through
`IPaymentProvider`, from `IPaymentProviderFactory.Get("stripe")` or as the default, and every response names the
version that answered. Where there is more than one gateway, `eQuanticPayment:Default` as `stripe`
(`eQuanticPayment__Default=stripe`) makes it this one. [How the configuration
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

The options can be written in code instead, and then the section is not read:

```csharp
services.AddPayments(payments => payments
    .AddStripe(o =>
    {
        o.ApiKey        = configuration["Stripe:ApiKey"]!;
        o.Version       = StripeApiVersion.V2025_04_30_Basil;
        o.WebhookSecret = configuration["Stripe:WebhookSecret"]; // whsec_…, to verify notifications
    }, asDefault: true));
```

## Settings

| Setting | Required | What it is |
|---|---|---|
| `ApiKey` | yes | the secret key, `sk_live_...` or `sk_test_...`, or a restricted one, `rk_...` |
| `Version` | | the `Stripe-Version` to pin: one of the four below, `2025-04-30.basil` by default |
| `BaseUrl` | | another address for the API, for a proxy or a mock, with its `/v1/` |
| `WebhookSecret` | | the signing secret of the webhook endpoint, `whsec_...`; without it, every notification is refused |
| `WebhookTolerance` | | how far from now an event may have been signed, as `hh:mm:ss`; `00:05:00` by default |

Several versions at once are a list, each item with all its settings, the key included.

With no credentials there, the gateway is left out and the application starts without it. With part of what is required, or
a setting that is misspelt or cannot be used, the application does not start, and the error names each setting by its path.

## Versions

| Option in code | With its name | What it talks to |
|---|---|---|
| `StripeApiVersion.V2024_06_20` | `stripe@2024-06-20` | the `Stripe-Version` header `2024-06-20` |
| `StripeApiVersion.V2025_04_30_Basil` (default) | `stripe@2025-04-30.basil` | the `Stripe-Version` header `2025-04-30.basil` |
| `StripeApiVersion.V2026_09_30_Endive` | `stripe@2026-09-30.endive` | the `Stripe-Version` header `2026-09-30.endive` |
| `StripeApiVersion.V2026_12_16_Endive` | `stripe@2026-12-16.endive` | the `Stripe-Version` header `2026-12-16.endive` |

At Endive, a PaymentIntent or a SetupIntent no longer takes `payment_method_types` (Stripe answers 400,
`payment_method_types_no_longer_supported`), so the provider names the one type each request is for in
`allowed_payment_method_types` there, and in `payment_method_types` at the versions before it, which do not
know the new field: `card`, `pix`, `boleto`, `mb_way` or `multibanco`. Nothing else in a request changes with the version, and the two
Endive versions get the same requests. The events Stripe sends follow the
version of the webhook endpoint, set in Stripe's Dashboard, not this one: move both together.

## Cards confirmed in the customer's browser

With Stripe's Payment Element the customer types the card (or pays with Apple Pay or Google Pay, which come
inside `card`) on a page Stripe.js runs, so no card data reaches you. A card charge with no card, the customer
present, is created for that page: unconfirmed, for `card`, and back `Pending` with the PaymentIntent's client
secret.

```csharp
var created = await stripe.Charges.CreateAsync(new CreateChargeRequest
{
    Amount         = Money.Eur(49.90m),
    Method         = PaymentMethodType.CreditCard,     // no Card: the browser brings one
    Customer       = new CustomerRequest { Name = "Joana Silva", Email = "joana@example.com" }, // the receipt
    ReferenceId    = "order-44",
    IdempotencyKey = "order-44:card",                  // a reload gets the same PaymentIntent back
});
var clientSecret = created.Data!.ClientSecret;         // to that customer's page only
```

```js
const stripe = Stripe(publishableKey);
const elements = stripe.elements({ clientSecret });
elements.create('payment').mount('#payment-element');
// On submit: 3-D Secure opens in a modal, and a card that needs no redirect does not leave the page.
const { error } = await stripe.confirmPayment({
  elements,
  confirmParams: { return_url: 'https://shop.example/checkout/done' },
  redirect: 'if_required',
});
```

The order moves on the events, not on what the page reports: `payment_intent.succeeded` carries the charge
`Paid`, and `payment_intent.payment_failed` carries it `Failed`, while the customer can still try another card
with the same client secret, so a later `payment_intent.succeeded` still pays the order. Before the customer
confirms, and while they authenticate (`requires_action`), the charge is `Pending`; with `Capture = false` it
comes back `Authorized` once confirmed, for `CaptureAsync`. More than one `Card.Installments` offers
installments, and the customer picks the plan in the Payment Element: Stripe takes a plan only when the payment is
confirmed.

The request carries no `confirm` and no payment method, and the client secret is on the charge `CreateAsync`
returns for it, nowhere else: a charge read again, captured, canceled or carried by an event has none, and the
`RawResponse` of every PaymentIntent, and of every notification, has it redacted. Stripe asks that it never be
stored or logged. A card charge with a token, a saved card or a card number is confirmed on the server, as
before. In an `<iframe>`, the Payment Element shows Apple Pay and Google Pay only when the frame allows them
(`allow="payment *"`), and the page that holds the frame serves over HTTPS.

## Saved cards, charged with the customer away

A subscription saves a card once and charges it on every cycle without the customer. The card is saved
through a SetupIntent that the customer's browser confirms with Stripe.js, so no card number reaches you:

```csharp
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;

var customer = await stripe.Customers.CreateAsync(new CustomerRequest
{
    Name = name, Email = email, Document = cpfOrCnpj, Address = address,
    IdempotencyKey = $"{accountId}:customer",
    Metadata = new Dictionary<string, string> { ["account_id"] = accountId },
});
var setup = await stripe.PaymentMethods.SetupAsync(new PaymentMethodSetupRequest
{
    CustomerId = customer.Data!.Id,
    IdempotencyKey = $"{accountId}:setup",
});
// The browser confirms setup.Data!.ClientSecret with stripe.confirmCardSetup(...); then:
var saved = await stripe.PaymentMethods.GetSetupAsync(setup.Data.Id); // Succeeded, with PaymentMethodId

var renewal = await stripe.Charges.CreateAsync(new CreateChargeRequest
{
    Amount = Money.Brl(49.90m),
    Method = PaymentMethodType.CreditCard,
    CustomerId = customer.Data.Id,
    Card = new CardDetails { PaymentMethodId = saved.Data!.PaymentMethodId },
    OffSession = true,
    IdempotencyKey = $"{attemptId}:create",
    AttemptedAt = attemptedAt,
});
```

A card Stripe declines, or one that asks for authentication with the customer away, is an outcome, not an
exception: `Success` is false, `Error.Code` is the decline code (`insufficient_funds`, `generic_decline`,
`authentication_required`…) and `Data` is still the charge, its id and its `Failed` status. After
`authentication_required`, the customer has to come back to pay. `PaymentMethods.ListAsync` lists every
one of a customer's saved cards (brand, last four digits, expiry), page after page, and `DetachAsync`
removes one. A setup's client secret comes back in `ClientSecret` only: the `RawResponse` kept for
auditing has it redacted.

`Customers.UpdateAsync` keeps the customer in step with yours: what the request leaves out (a phone, an
address or its second line, a document) is cleared at Stripe too. A customer is created under its
`IdempotencyKey`, so a retried create answers with the customer the first try made (a key reused with
other parameters is refused), and keeps its `Metadata` (your id for it, for one) beside the `document`
entry this package writes.

A Brazilian Stripe account takes Visa and Mastercard credit cards and foreign debit cards: no Elo,
Hipercard, Amex, Brazilian debit or installments.

## Boleto

A boleto needs its payer whole, in `CreateChargeRequest.Customer`: name, email, CPF or CNPJ and full address.
Without any of them, the request is refused before it reaches Stripe (`boleto_payer_incomplete`). The name and
address go in ASCII (`São João` becomes `Sao Joao`), as Stripe asks. `Boleto.DueDate` becomes
`expires_after_days`, counted in São Paulo days, where Stripe ends the voucher at 23:59; 0 to 60 days.

The charge comes back pending with the voucher: `Boleto.DigitableLine`, `PdfUrl`, `HostedUrl` and `ExpiresAt`.
Stripe confirms a payment up to one business day after it is made (`payment_intent.succeeded`), and a voucher
that expires unpaid fails the PaymentIntent (`payment_intent.payment_failed`), which reads as `Expired`. A
boleto cannot be refunded or disputed through Stripe.

## MB WAY and Multibanco

Portugal's two methods, for an account that takes them: registered in Europe, or in the US. Stripe refuses
both for an account in Brazil. Both are in EUR only, from 0.50 EUR to 5,000.00 EUR for MB WAY and to
99,999.00 EUR for Multibanco; a charge in another currency (`currency_unsupported`, as a `Money` left at
its BRL default would be) or outside those limits (`amount_out_of_range`) is refused before it reaches
Stripe. Neither takes manual capture or a charge with the customer away.

```csharp
var mbWay = await stripe.Charges.CreateAsync(new CreateChargeRequest
{
    Amount      = Money.Eur(25.00m),
    Method      = PaymentMethodType.MbWay,
    MbWay       = new MbWayDetails { PhoneNumber = "912 345 678" },
    ReferenceId = "order-42",
});

var multibanco = await stripe.Charges.CreateAsync(new CreateChargeRequest
{
    Amount      = Money.Eur(99.00m),
    Method      = PaymentMethodType.Multibanco,
    Customer    = new CustomerRequest { Name = "Joana Silva", Email = "joana@example.com" },
    ReferenceId = "order-43",
});
var voucher = multibanco.Data!.Multibanco!; // Entity, Reference, ExpiresAt, HostedUrl
```

MB WAY sends the phone as `billing_details[phone]`, in international form (`+351912345678` from
`912 345 678`, `00351 912 345 678` or `+351 912-345-678`); without a phone number, or with something that is
not one, the charge is refused with `mb_way_phone_invalid`. Stripe pushes the payment to the customer's MB
WAY app, and the charge stays `Pending` while they approve it, for up to four minutes: approved, it is
`Paid`; declined, `Failed`; left unanswered, `Expired`.

Multibanco sends the customer's email as `billing_details[email]`; without one, the charge is refused with
`multibanco_email_required`. The charge comes back `Pending` with the voucher, which the customer pays at an
ATM or in online banking within seven days, for the charge's amount. Read again once paid, it keeps the
entity and reference. A voucher past its expiry reads as `Processing` for up to four days, while Stripe waits
for a late bank notice, and then as `Expired`. Canceling the charge invalidates its voucher.

Neither settles while the customer is on the page, so the order moves on the events Stripe sends:
`payment_intent.succeeded`, `payment_intent.payment_failed`, `payment_intent.canceled` and
`payment_intent.processing`, each carrying the charge (below).

## Notifications

With the endpoint's signing secret in `WebhookSecret`, the provider verifies what Stripe sends and parses it:

```csharp
using eQuantic.Payment.Models.Requests;

var response = stripe.Notifications.Verify(new NotificationRequest
{
    Body    = rawBody,                  // the request body exactly as it arrived
    Headers = headers,                  // Stripe-Signature among them
});

if (response.Success)
{
    var notification = response.Data!; // Id, Type, CreatedAt, ObjectId, ObjectType, LiveMode
    var charge = notification.Charge;  // the PaymentIntent, when the event is about one: Status, Method, ReferenceId…
}
```

A forged or altered event, one signed more than `WebhookTolerance` (five minutes) away from now, one
without a valid `Stripe-Signature`, and a signed body that is not a Stripe event all answer a failure with
its reason. Stripe retries an event for up to
three days and promises no order, so deduplicate by `Id` and read the object again before acting on it.

An event about a PaymentIntent carries it as the unified charge (`Charge`), as the event rendered it, in the
version of the webhook endpoint: its status, method, amount, reference id and, for Multibanco, its voucher. The
client secret the event's PaymentIntent holds is neither on the charge nor in the `RawResponse`.
An event about anything else carries none, and so does a PaymentIntent the model cannot read: the event is
still verified, to be acknowledged.

## Good to know

- Requests are form-encoded with a Bearer secret key; every PaymentIntent is read with `latest_charge` expanded, so card, Pix, boleto and Multibanco details come back inline.
- Every `RawResponse` keeps Stripe's body for auditing, with each `client_secret` in it replaced by `[redacted]`.
- A PaymentIntent waiting for a payment method after a failed attempt reads as `Failed`, or `Expired` when the attempt expired (an unpaid boleto, Pix or Multibanco voucher, an unanswered MB WAY push); one that has not been attempted, or waits for the customer (`requires_action`), reads as `Pending`, and one Stripe is still settling (`processing`) as `Processing`.
- Several API versions can be registered in one application, each with its own key: a request carries only its own registration's.
- A charge reads `DebitCard` when Stripe says its card's funding is debit, however it was asked for.
- An `IdempotencyKey` on a create, capture, cancel or refund goes as `Idempotency-Key`: for 24 hours, Stripe answers a retry under the same key with the first response, and refuses one whose parameters differ.

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
