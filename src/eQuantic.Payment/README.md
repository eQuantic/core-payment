# eQuantic.Payment

One contract for every payment gateway: the same request, the same response, and the provider and API
version that answered, always. The gateways live in their own packages and plug into this one.

## Install

```bash
dotnet add package eQuantic.Payment
dotnet add package eQuantic.Payment.Stripe   # or any other provider package
```

## Register

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Stripe;

services.AddPayments(payments => payments
    .AddStripe(o => o.ApiKey = configuration["Stripe:ApiKey"]!, asDefault: true));
```

## Charge

```csharp
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;

var provider = factory.GetDefault();                 // IPaymentProviderFactory, from DI
var response = await provider.Charges.CreateAsync(new CreateChargeRequest
{
    Amount      = Money.Brl(49.90m),
    Method      = PaymentMethodType.Pix,
    ReferenceId = "order-42",
    Customer    = new CustomerRequest { Name = "João Silva", Email = "joao@example.com", Document = "123.456.789-09" },
});

if (response.Success)
{
    Console.WriteLine($"{response.Data!.Id} via {response.Provider.Key}");
}
```

Which gateway answers is configuration: the code above, and the reads, captures, cancels and refunds that
follow, are the same on every one that takes the payment method. A suite in the repository runs that same code
on every provider and version, against the answers each gateway's reference shows.

## What is in it

- **Contracts**: `IPaymentProvider` with its `Charges`, `Refunds`, `Customers`, `PaymentMethods` and
  `Notifications` operations, and `IPaymentProviderFactory`, which resolves a provider by name, by name and
  version, or the default. `Notifications.Verify` checks that a webhook came from the gateway before parsing
  it; `PaymentMethods` saves a customer's card to charge it later with the customer away
  (`CreateChargeRequest.OffSession`); `Customers.UpdateAsync` keeps a customer in step. A provider that does
  not do one of these yet answers with a failure.
- **The unified model**: `CreateChargeRequest`, `CaptureRequest`, `CancelRequest`, `RefundRequest`,
  `CustomerRequest`; `Charge`, `Customer`, `Refund`, with the Pix, boleto, Multibanco and card details each
  method returns, and the client secret of a card charge the customer's browser confirms (`Charge.ClientSecret`); `Money` in the currency's smallest unit, BRL unless told otherwise (`Money.Brl`,
  `Money.Eur`). The methods are card, debit card, Pix and boleto for Brazil, and MB WAY and Multibanco for
  Portugal, in euros; a provider that does not take a method answers `payment_method_type_unsupported`
  (`UnsupportedPaymentMethodType`) before sending anything.
- **Notifications**: a verified `PaymentNotification` names the event and its object, and carries the charge
  when the object is one (`PaymentNotification.Charge`), so a webhook knows the payment's status, method and
  reference id without another call.
- **`PaymentResponse<T>`**: the result or a `PaymentError`, the provider and version that answered, and
  the gateway's raw body for auditing. A failure can still carry what the gateway returned about the object:
  a declined charge comes back with its id and status.
- **The registration**: `AddPayments(...)` and the `PaymentBuilder` the provider packages extend.

## What each gateway needs

What a gateway requires, and only you know, has a place in the request, with one meaning everywhere. Fill it in
once and any gateway takes its part:

- `CustomerIpAddress`: the customer's IP address.
- `ReturnUrl`: where the customer's browser comes back to.
- `CardDetails.Authentication`: what the 3-D Secure authentication of the card answered (`Eci`, `Cavv`, `Xid`,
  the transaction ids and the version), or only the `Id` when the gateway's own authenticator made it.
- `Customer.Address.Line1`: street, number and neighborhood, separated by commas (`Avenida Paulista, 1000, Bela
  Vista`). Each gateway gets them in its own fields; a line with no number goes as `S/N`.

A charge that lacks something its gateway requires in every case comes back, before anything is sent, as a failure
with the code `payment_data_missing` that names the part to fill in:

| Gateway | Required here |
|---|---|
| Pagar.me v5 | the customer, or the `CustomerId` of one it has |
| Mercado Pago | the customer; for a card, its token and brand; for a boleto through the Orders API, the document and the address with its neighborhood |
| PagSeguro / PagBank | the customer and their document; for a boleto, the address with its neighborhood; for a debit card, its authentication |
| Cielo | a card's brand; for a debit card, its authentication; for a boleto, the address with its neighborhood and the bank (`CieloOptions.BoletoProvider`) |
| Asaas | the customer, or the `CustomerId` of one it has; for a card's number, the customer's IP address, document, phone and address |
| Efí Cobranças | for a card, its token |
| Adyen | the amount of a capture |

What depends on the merchant's contract is left for the gateway to judge, and its answer comes back.
A `CustomerId`, a `CustomerIpAddress`, a `ReturnUrl` or a card's token left blank is one not given, so a form's empty
field reaches no gateway.

## Refunds, captures and cancels

- `Refund.Status` says whether the customer has the money, whichever way the gateway gave it back: `Refunded` for a
  refund that worked, whole or in part, and for a sale voided the same day; `Processing` while it is under way;
  `Failed` when it was refused; `Canceled` when the refund itself was canceled. It is never `Paid` or
  `PartiallyRefunded`, which describe a charge. The gateway's own word is in `ProviderStatus`, and how much went back
  in `Amount`.
- A refund with no amount gives the whole charge back; with one, that amount.
- A capture takes the amount asked or nothing. Asaas and Mercado Pago's Orders API capture only the whole amount
  authorized, so any other is refused with `partial_capture_unsupported` and nothing is captured.
- The id a create returned works in every later call, before and after the customer pays.
- What a gateway refuses, its credentials included, is a failed response and never an exception. Only a network
  failure throws.

## MB WAY and Multibanco

Portugal's two methods go through the same `Charges.CreateAsync` as any other, in euros. MB WAY takes the
customer's phone number as they typed it (`MbWayDetails.PhoneNumber`), and every gateway gets it in
international form (`MbWayDetails.InternationalPhoneNumber`: `912 345 678` is `+351912345678`, and a
number from elsewhere keeps its country code). Multibanco comes back with the voucher the customer pays
(`Charge.Multibanco`: `Entity`, `Reference`, `ExpiresAt`, `HostedUrl`). Both settle later, so the charge
comes back `Pending`, and its status moves through reads and notifications.

```csharp
var response = await provider.Charges.CreateAsync(new CreateChargeRequest
{
    Amount = Money.Eur(25.00m),
    Method = PaymentMethodType.MbWay,
    MbWay  = new MbWayDetails { PhoneNumber = "912 345 678" },
});
```

## Cards confirmed in the browser

A card charge with no `Card`, the customer present, is one the customer's browser confirms through the
gateway's own SDK, so no card data reaches your server. On Stripe it comes back `Pending` with
`Charge.ClientSecret`, which the page hands to Stripe.js and its Payment Element (a card, Apple Pay or Google
Pay); the outcome arrives as a notification, like any asynchronous payment.

```csharp
var created = await provider.Charges.CreateAsync(new CreateChargeRequest
{
    Amount      = Money.Eur(49.90m),
    Method      = PaymentMethodType.CreditCard,   // no Card
    ReferenceId = "order-44",
});
var clientSecret = created.Data!.ClientSecret;   // to that customer's page only
```

The client secret is on that result only: a charge read again or carried by a notification has none, and the
raw body kept for auditing has it redacted. Hand it to the customer's page, and never store or log it.

## Retries

What moves money (create, capture, cancel and refund) takes an `IdempotencyKey`, so a retry after a timeout
is answered with the first result instead of charging twice. Use one key per operation, derived from your own
id for the attempt and the operation (`attempt-42:create`, `attempt-42:refund`), and reuse it only to retry
that same request: a gateway refuses a key reused with other parameters, with its own code or, on Efí's Pix API
and on Pagar.me v5, with `idempotency_key_reused` (`ReusedIdempotencyKey.Code`). Set `AttemptedAt` with the key, to
the moment of the first try, and send it again with every retry, so what counts from the moment of the request
(a Pix expiry, a boleto's days) comes out the same; left out, each call counts from its own moment. Keep the
key to 64 characters, Adyen's limit. The table below says what each gateway gets. A customer's creation takes
a key too (`CustomerRequest.IdempotencyKey`): Stripe sends it, and the other gateways ignore it.

A retry sent while the first request is still running fails with `idempotency_key_in_use` (`IdempotencyKeyInUse.Code`)
on Stripe and on Pagar.me v5. What became of the first is not known yet, so retry with the same key, never with a new
one.

## Providers

| Package | Gateway | Idempotency key |
|---|---|---|
| `eQuantic.Payment.Stripe` | Stripe | `Idempotency-Key`, the caller's; none without one |
| `eQuantic.Payment.Pagarme` | Pagar.me | v5: `Idempotency-Key`, the caller's; none without one. v4: none sent |
| `eQuantic.Payment.MercadoPago` | Mercado Pago | `X-Idempotency-Key`, the caller's; without one, a fresh key, except on a Payments API capture or cancel, which carries none |
| `eQuantic.Payment.PagSeguro` | PagSeguro / PagBank | `x-idempotency-key`, the caller's or a fresh one |
| `eQuantic.Payment.Cielo` | Cielo | none sent |
| `eQuantic.Payment.Adyen` | Adyen | `Idempotency-Key`, the caller's or a fresh one |
| `eQuantic.Payment.Asaas` | Asaas | none sent |
| `eQuantic.Payment.Efi` | Efí (Gerencianet) | Pix: the charge's `txid` and the refund's id, made from the caller's key, or random without one. Cobranças: none sent |

Stripe's requests are checked against the schema Stripe publishes, and in its test mode. The other gateways are
checked against their documentation only, not against their sandboxes.

Source, design notes and the other packages: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
