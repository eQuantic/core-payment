# Ledger

What happened in this repository, one line per event, oldest first. Each line cites the issue the
event closed or, for what came before issues were kept here, its pull request or commits. What each
release holds is in [`CHANGELOG.md`](../CHANGELOG.md).

- 2026-07-21 · The unified payment abstraction, with Pagar.me and Stripe, then Mercado Pago, then Cielo, PagSeguro, Adyen, Efí and Asaas (`ca753c9`, `5660c5c`, `4d25304`)
- 2026-09-30 · CI on GitHub Actions builds, tests and packs, and every package carries its own README and the eQuantic icon (#1)
- 2026-09-30 · A merge to `main` releases through semantic-release, and 1.0.0 is on nuget.org (#2)
- 2026-10-01 · Verified gateway notifications, Stripe's signature first, released as 1.1.0 (#7, eQuantic/equantic-subscription-api#117)
- 2026-10-01 · The caller's idempotency key on create, capture, cancel and refund, released as 1.2.0 (#8, eQuantic/equantic-subscription-api#60)
- 2026-10-01 · Saved cards charged with the customer away, customers kept in step, and boleto, on Stripe, released as 1.3.0 (#9, eQuantic/equantic-subscription-api#133; part of eQuantic/equantic-subscription-api#118 and eQuantic/equantic-subscription-api#119)
- 2026-10-01 · The working agreement lives in the repository: the Workflow section of `CLAUDE.md` and `AGENTS.md`, the session-start hook, and planning in the central OpenSpec store, eQuantic/equantic-specs (#10)
- 2026-11-01 · Stripe's API version `2026-09-30.endive` can be pinned: PaymentIntents and SetupIntents name their payment method types in `allowed_payment_method_types` there, checked against stripe-mock's schema and in Stripe's test mode (eQuantic/equantic-billing#139)
- 2026-11-01 · Releases reach nuget.org through Trusted Publishing, after the organization's long-lived NuGet key expired with 1.4.0 tagged and unpublished, and a tag already cut can be published again by hand (#18)
- 2026-11-05 · MB WAY and Multibanco, in EUR, through Stripe at every pinned version, refused by every other provider, and a verified notification carries the PaymentIntent it is about as a charge, released as 1.5.0 (#21)
- 2026-11-05 · A card charge through Stripe can be confirmed in the customer's browser, with the Payment Element: created unconfirmed with no card, it comes back pending with its client secret, which every PaymentIntent's and notification's raw body now has redacted (#23)
- 2026-12-26 · The same call means the same thing on every gateway: requests, answers and refund statuses corrected against each gateway's reference, the customer's IP address, the return address and a card's authentication in the unified request, and a contract suite every provider has to join (#34)
- 2026-12-26 · Stripe's API version `2026-12-16.endive` can be pinned: it takes the requests `2026-09-30.endive` takes, each version checked against its own schema in stripe-mock (#35)
- 2026-12-26 · The working agreement keeps the company site's documentation current: a change a developer using the packages can observe is documented on equantic.tech too, and its pull request says where (#41)
- 2026-12-26 · A Pix charge or refund retried on Efí with the same `IdempotencyKey` is made once: the key makes the `txid` and the refund's id, a repeated one is answered with what the first try made, a key reused with other parameters is refused with `idempotency_key_reused`, and a refusal of Efí's Pix API carries its own code and message (#39)
- 2026-12-26 · The default gateway, and its version, is chosen by configuration: the `eQuanticPayment` section is recognized by itself and wins over `asDefault`, a gateway nobody registered stops the application at startup, and `AddPayments` takes another section (#38)
- 2026-12-26 · A charge, capture, cancel or refund on Pagar.me v5 carries the caller's `IdempotencyKey`, so a retried charge is made once: a key that already made something else is refused with `idempotency_key_reused`, and a first request still running reads `idempotency_key_in_use`, to retry with the same key (#44)
- 2026-12-26 · Each gateway's options come from the configuration: `AddStripe()` and the other seven take credentials, version and the rest from their section of `eQuanticPayment`, a gateway with no credentials is left out, a setting that is missing, misspelt or cannot be used stops the application at startup by its full path and never with its value, two versions are a list, and Efí's certificate is a file or a text. The options written in code win (#46)
