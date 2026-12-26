# eQuantic.Payment.PagSeguro

PagSeguro / PagBank for [eQuantic.Payment](https://github.com/eQuantic/core-payment). A typed client for PagSeguro's Orders API and the adapter that speaks eQuantic.Payment's unified model: Pix, boleto and cards, and refunds.

## Install

```bash
dotnet add package eQuantic.Payment.PagSeguro
```

## Register

```csharp
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.PagSeguro;

services.AddPayments(payments => payments
    .AddPagSeguro(o =>
    {
        o.Token = configuration["PagSeguro:Token"]!;
    }, asDefault: true));
```

The provider then answers through `IPaymentProvider`, from `IPaymentProviderFactory.Get("pagseguro")` or as
the default, and every response names the version that answered.

Which gateway is the default can be a setting instead of code: `eQuanticPayment:Default` as `pagseguro`, in
`appsettings.json` or in the environment (`eQuanticPayment__Default=pagseguro`), makes it this one. [How the setting
works](https://github.com/eQuantic/core-payment/blob/main/src/eQuantic.Payment/README.md#choose-the-gateway-by-configuration).

## Versions

| Option | In the setting | What it talks to |
|---|---|---|
| `PagSeguroApiVersion.Orders` (default) | `pagseguro@orders` | orders and charges, centavos, Bearer auth |

## Good to know

- Every method goes in the order's `charges[]`, Pix included. A Pix created before in the deprecated `qr_codes[]` is still read.
- A Pix is known by its order's id (`ORDE_…`) for life: read, captured, canceled and refunded by it, before and after the customer pays. Refunding one nobody paid is a failure, and nothing is sent.
- A refund is a cancel with an amount, and reads `Refunded`, whole or in part; the charge, read again, reads `PartiallyRefunded` when part of it went back.
- Every charge needs the customer and their document; a boleto, the address with its neighborhood; a debit card, `CardDetails.Authentication`, the result of its 3-D Secure authentication. What is missing is answered with `payment_data_missing`, naming it, and nothing is sent.
- A boleto's instructions go over its two lines of 75 characters.
- Creates, captures, cancels and refunds carry `x-idempotency-key`: the request's `IdempotencyKey`, or a fresh key when it has none.
- The requests and answers are checked against PagBank's documentation, not against its sandbox.
- MB WAY and Multibanco, which PagSeguro does not take here, are refused with `payment_method_type_unsupported` before anything is sent: they go through `eQuantic.Payment.Stripe`.

Source and the other providers: [https://github.com/eQuantic/core-payment](https://github.com/eQuantic/core-payment).
