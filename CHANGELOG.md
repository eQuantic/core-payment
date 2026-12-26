# Changelog

## [1.9.1](https://github.com/eQuantic/core-payment/compare/v1.9.0...v1.9.1) (2026-12-26)

### Bug Fixes

* a charge or refund retried on Pagar.me v5 carries its idempotency key ([99b463d](https://github.com/eQuantic/core-payment/commit/99b463d625b6fe8b91ea5341c93aaaf4dd780ac0))

## [1.9.0](https://github.com/eQuantic/core-payment/compare/v1.8.1...v1.9.0) (2026-12-26)

### Features

* the default gateway is chosen by configuration ([7fe4d08](https://github.com/eQuantic/core-payment/commit/7fe4d08af441325caa4d88981c208c409b2416eb))

## [1.8.1](https://github.com/eQuantic/core-payment/compare/v1.8.0...v1.8.1) (2026-12-26)

### Bug Fixes

* a Pix charge or refund retried on Efí with the same key is made once ([7a5fa12](https://github.com/eQuantic/core-payment/commit/7a5fa12000b33cf7866a733f776bfffdc01022a2))

## [1.8.0](https://github.com/eQuantic/core-payment/compare/v1.7.0...v1.8.0) (2026-12-26)

### Features

* Stripe's API version 2026-12-16.endive can be pinned ([f202dd9](https://github.com/eQuantic/core-payment/commit/f202dd9610b3105eb0a47562da432211e7185733))

## [1.7.0](https://github.com/eQuantic/core-payment/compare/v1.6.0...v1.7.0) (2026-12-26)

### Features

* the same call means the same thing on every gateway ([f0a76af](https://github.com/eQuantic/core-payment/commit/f0a76af11f9f34f8c203cf4d8696e47b88605902))

## [1.6.0](https://github.com/eQuantic/core-payment/compare/v1.5.0...v1.6.0) (2026-11-05)

### Features

* a card charge through Stripe confirmed in the customer's browser ([4a3db20](https://github.com/eQuantic/core-payment/commit/4a3db2039a9e3452ef5a819c0a44cab259ff4fc0))

## [1.5.0](https://github.com/eQuantic/core-payment/compare/v1.4.0...v1.5.0) (2026-11-05)

### Features

* MB WAY and Multibanco, in EUR, through Stripe ([2b97d03](https://github.com/eQuantic/core-payment/commit/2b97d033b2de04d7d057e212d292edff08774f31))

## [1.4.0](https://github.com/eQuantic/core-payment/compare/v1.3.0...v1.4.0) (2026-11-01)

### Features

* Stripe's API version 2026-09-30.endive can be pinned ([949f863](https://github.com/eQuantic/core-payment/commit/949f863171a73dd1ade95d628eab2c1596333b90))
* Stripe's API version 2026-09-30.endive can be pinned ([b731d51](https://github.com/eQuantic/core-payment/commit/b731d5196e7076272fe992eae93186d4074be02c))

## [1.3.0](https://github.com/eQuantic/core-payment/compare/v1.2.0...v1.3.0) (2026-10-01)

### Features

* saved cards charged with the customer away, and boleto, on Stripe ([#9](https://github.com/eQuantic/core-payment/issues/9)) ([a0b3e61](https://github.com/eQuantic/core-payment/commit/a0b3e61a2c47669fa4cb835242927afa7dad4879)), closes [eQuantic/equantic-subscription-api#118](https://github.com/eQuantic/equantic-subscription-api/issues/118) [eQuantic/equantic-subscription-api#133](https://github.com/eQuantic/equantic-subscription-api/issues/133) [eQuantic/equantic-subscription-api#119](https://github.com/eQuantic/equantic-subscription-api/issues/119)

## [1.2.0](https://github.com/eQuantic/core-payment/compare/v1.1.0...v1.2.0) (2026-10-01)

### Features

* the caller's idempotency key on create, capture, cancel and refund ([#8](https://github.com/eQuantic/core-payment/issues/8)) ([ae0d5b5](https://github.com/eQuantic/core-payment/commit/ae0d5b576df50fe35355fd6edad1eaeced3b400f))

## [1.1.0](https://github.com/eQuantic/core-payment/compare/v1.0.0...v1.1.0) (2026-10-01)

### Features

* verified gateway notifications, Stripe's signature first ([#7](https://github.com/eQuantic/core-payment/issues/7)) ([3b9d260](https://github.com/eQuantic/core-payment/commit/3b9d260c4afd2c42a25e81f202a455468f425f76))

## 1.0.0 (2026-09-30)

### Features

* add Cielo, PagSeguro, Adyen, Efí and Asaas providers ([4d25304](https://github.com/eQuantic/core-payment/commit/4d25304d4fbeed461a449b06410c501fd2e56e7d))
* add Mercado Pago provider (Payments and Orders APIs) ([5660c5c](https://github.com/eQuantic/core-payment/commit/5660c5c523c313e8d0fc5b0323b23dd81f4ffb9e))
* add unified payment abstraction with Pagar.me and Stripe ([ca753c9](https://github.com/eQuantic/core-payment/commit/ca753c9afd42b4c115611d9008b8b2143e1100ed))
