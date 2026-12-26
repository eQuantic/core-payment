using eQuantic.Payment.Adyen;
using eQuantic.Payment.Adyen.V71;
using eQuantic.Payment.Asaas;
using eQuantic.Payment.Asaas.V3;
using eQuantic.Payment.Cielo;
using eQuantic.Payment.Cielo.V3;
using eQuantic.Payment.Efi;
using eQuantic.Payment.Efi.Cobrancas;
using eQuantic.Payment.Efi.Pix;
using eQuantic.Payment.MercadoPago;
using eQuantic.Payment.MercadoPago.Customers;
using eQuantic.Payment.MercadoPago.Orders;
using eQuantic.Payment.MercadoPago.Payments;
using eQuantic.Payment.Models;
using eQuantic.Payment.Pagarme;
using eQuantic.Payment.Pagarme.V4;
using eQuantic.Payment.Pagarme.V5;
using eQuantic.Payment.PagSeguro;
using eQuantic.Payment.PagSeguro.Orders;
using eQuantic.Payment.Stripe;
using eQuantic.Payment.Stripe.V1;
using eQuantic.Payment.Tests.Fakes;
using static eQuantic.Payment.Models.PaymentMethodType;
using static eQuantic.Payment.Models.PaymentStatus;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>
/// Every provider and version in the packages, answering with what its gateway's reference shows. The ids differ from
/// page to page of a reference, so a read, a refund and a cancel answer about the id the creation returned.
/// </summary>
public static class Gateways
{
    public static readonly IReadOnlyList<GatewayContract> All =
    [
        PagarmeV5(),
        PagarmeV4(),
        MercadoPagoPayments(),
        MercadoPagoOrders(),
        PagBank(),
        CieloV3(),
        AsaasV3(),
        EfiPix(),
        EfiCobrancas(),
        AdyenV71(),
        .. Enum.GetValues<StripeApiVersion>().Select(StripeV1),
    ];

    public static GatewayContract Named(string name) => All.Single(gateway => gateway.Name == name);

    private static DocumentedAnswer Answer(string name) => DocumentedAnswer.Read(name);

    private static GatewayContract PagarmeV5()
    {
        const string Id = "ch_K2rJ5nlHwTE4qRDP";
        var canceled = Answer("pagarme-v5/charge-canceled").With("id", Id);

        return new GatewayContract("pagarme@v5", gateway => new PagarmeProviderV5(new PagarmeClientV5(gateway.Client(PagarmeDefaults.V5BaseUrl)), TestMapperFactory.Create()))
        {
            Creates =
            [
                (Pix, Id, Order("order-pix", Pending)),
                (Boleto, Id, Order("order-boleto", Pending)),
                (CreditCard, "ch_p4lnAGyU0GT1E9MZ", Order("order-card", Authorized)),
                (DebitCard, "ch_p4lnAGyU0GT1E9MZ", new Exchange(gateway => gateway.On("POST", "/core/v5/orders", OrderAsked("order-card").With("charges[0].payment_method", "debit_card")), Authorized)),
            ],
            Read = new Exchange(gateway => gateway.On("GET", $"/core/v5/charges/{Id}", Answer("pagarme-v5/order-pix").Part("charges[0]")), Pending),
            WholeRefund = new Exchange(gateway => gateway.On("DELETE", $"/core/v5/charges/{Id}", canceled), Refunded),
            PartRefund = new Exchange(gateway => gateway.On("DELETE", $"/core/v5/charges/{Id}", canceled.With("status", "paid").With("last_transaction.status", "partial_refunded")), Refunded, "\"amount\":500"),
            Cancel = new Exchange(gateway => gateway.On("DELETE", $"/core/v5/charges/{Id}", canceled.With("last_transaction.status", "voided")), Canceled),
        };

        static Exchange Order(string answer, PaymentStatus status) => new(gateway => gateway.On("POST", "/core/v5/orders", OrderAsked(answer)), status);

        // An order says what it was asked, and the page of the reference shows the order of another request.
        static DocumentedAnswer OrderAsked(string answer) => Answer($"pagarme-v5/{answer}")
            .With("amount", TestCharge.Of(Pix).Amount.AmountInCents)
            .With("code", TestCharge.Of(Pix).ReferenceId)
            .With("customer.email", TestCharge.Customer().Email);
    }

    private static GatewayContract PagarmeV4()
    {
        const string Id = "1830855";
        var card = Answer("pagarme-v4/transaction-paid");
        var refunded = Answer("pagarme-v4/transaction-refunded").With("id", 1830855);
        var pix = card.With("status", "waiting_payment").With("payment_method", "pix").With("pix_qr_code", "00020101021226480019BR.COM.STONE.QRCODE");
        var boleto = card.With("status", "waiting_payment").With("payment_method", "boleto").With("boleto_url", "https://pagar.me").With("boleto_barcode", "1234 5678");

        return new GatewayContract("pagarme@v4", gateway => new PagarmeProviderV4(new PagarmeClientV4(gateway.Client(PagarmeDefaults.V4BaseUrl), "ak_test"), TestMapperFactory.Create()))
        {
            Creates =
            [
                (Pix, Id, Transaction(pix, Pending)),
                (Boleto, Id, Transaction(boleto, Pending)),
                (CreditCard, Id, Transaction(card, Paid)),
                (DebitCard, Id, Transaction(card.With("payment_method", "debit_card"), Paid)),
            ],
            Read = new Exchange(gateway => gateway.On("GET", $"/1/transactions/{Id}", pix), Pending),
            WholeRefund = new Exchange(gateway => gateway.On("POST", $"/1/transactions/{Id}/refund", refunded), Refunded),
            PartRefund = new Exchange(gateway => gateway.On("POST", $"/1/transactions/{Id}/refund", refunded.With("status", "paid").With("refunded_amount", 500)), Refunded, "\"amount\":500"),
            Cancel = new Exchange(gateway => gateway.On("POST", $"/1/transactions/{Id}/refund", refunded), Refunded),
        };

        static Exchange Transaction(DocumentedAnswer answer, PaymentStatus status) => new(gateway => gateway.On("POST", "/1/transactions", answer), status);
    }

    private static GatewayContract MercadoPagoPayments()
    {
        const string Id = "20359978";
        var pix = Answer("mercadopago-payments/payment-pix");
        var refund = Answer("mercadopago-payments/refund").With("payment_id", 20359978);

        return new GatewayContract("mercadopago@payments", gateway =>
        {
            var http = gateway.Client(MercadoPagoDefaults.BaseUrl);
            return new MercadoPagoPaymentsProvider(new MercadoPagoPaymentsClient(http), new MercadoPagoCustomerClient(http), TestMapperFactory.Create());
        })
        {
            GivesTheBoletoLine = false,
            Creates =
            [
                (Pix, Id, Payment(pix, Pending)),
                (Boleto, Id, Payment(Answer("mercadopago-payments/payment-boleto"), Pending)),
                (CreditCard, Id, Payment(Answer("mercadopago-payments/payment-card"), Paid)),
                (DebitCard, Id, Payment(Answer("mercadopago-payments/payment-card").With("payment_type_id", "debit_card"), Paid)),
            ],
            Read = new Exchange(gateway => gateway.On("GET", $"/v1/payments/{Id}", pix with { Status = 200 }), Pending),
            WholeRefund = new Exchange(gateway => gateway.On("POST", $"/v1/payments/{Id}/refunds", refund), Refunded),
            PartRefund = new Exchange(gateway => gateway.On("POST", $"/v1/payments/{Id}/refunds", refund.With("amount", 5)), Refunded, "\"amount\":5"),
            Cancel = new Exchange(gateway => gateway.On("PUT", $"/v1/payments/{Id}", (pix with { Status = 200 }).With("status", "cancelled").With("status_detail", "by_collector")), Canceled),
        };

        static Exchange Payment(DocumentedAnswer answer, PaymentStatus status) => new(gateway => gateway.On("POST", "/v1/payments", answer), status);
    }

    private static GatewayContract MercadoPagoOrders()
    {
        const string Id = "ORDTST01KB00C5QRFKWERZQW5D6THPYQ";
        var pix = Answer("mercadopago-orders/order-pix");
        var refunded = Answer("mercadopago-orders/order-refunded").With("id", Id);

        return new GatewayContract("mercadopago@orders", gateway =>
        {
            var http = gateway.Client(MercadoPagoDefaults.BaseUrl);
            return new MercadoPagoOrdersProvider(new MercadoPagoOrdersClient(http), new MercadoPagoCustomerClient(http), TestMapperFactory.Create());
        })
        {
            Creates =
            [
                (Pix, Id, Order("order-pix", Pending)),
                (Boleto, "ORDTST01KB017NDRQ7ZHETXWFF7V3TZX", Order("order-boleto", Pending)),
                (CreditCard, "ORDTST01KB0JDVXYPD6HPP2HSJDKH8FG", Order("order-card", Paid)),
                (DebitCard, "ORDTST01KB0JDVXYPD6HPP2HSJDKH8FG", Order("order-debit", Paid)),
            ],
            Read = new Exchange(gateway => gateway.On("GET", $"/v1/orders/{Id}", pix), Pending),
            WholeRefund = new Exchange(gateway => gateway.On("POST", $"/v1/orders/{Id}/refund", refunded), Refunded),
            PartRefund = new Exchange(
                gateway => gateway
                    .On("GET", $"/v1/orders/{Id}", pix)
                    .On("POST", $"/v1/orders/{Id}/refund", refunded.With("status_detail", "partially_refunded").With("transactions.refunds[0].amount", "5.00")),
                Refunded,
                """{"transactions":[{"id":"PAY01KB00C5QRFKWERZQW5DX6XMMJ","amount":"5.00"}]}"""),
            Cancel = new Exchange(gateway => gateway.On("POST", $"/v1/orders/{Id}/cancel", Answer("mercadopago-orders/order-canceled").With("id", Id)), Canceled),
        };

        static Exchange Order(string answer, PaymentStatus status) => new(gateway => gateway.On("POST", "/v1/orders", Answer($"mercadopago-orders/{answer}")), status);
    }

    private static GatewayContract PagBank()
    {
        const string Id = "ORDE_3D560F48-E086-4F3C-A5A1-B7AB7BEACC2C";
        const string Payment = "CHAR_3DED16B7-BD4C-4187-945D-26D165719B86";
        var paid = Answer("pagbank/order-pix-paid").With("id", Id);

        return new GatewayContract("pagseguro@orders", gateway => new PagSeguroOrdersProvider(new PagSeguroOrdersClient(gateway.Client(PagSeguroDefaults.BaseUrl)), TestMapperFactory.Create()))
        {
            Creates =
            [
                (Pix, Id, Order("order-pix-waiting", Pending)),
                (Boleto, "CHAR_60269EC9-9723-444D-AA49-C42813AF9613", Order("order-boleto", Pending)),
                (CreditCard, "CHAR_67FC568B-00D8-431D-B2E7-755E3E6C66A0", Order("order-card", Paid)),
                (DebitCard, "CHAR_F0796438-5C00-430B-8B15-D880F38CEBE0", Order("order-debit", Paid)),
            ],
            Read = new Exchange(gateway => gateway.On("GET", $"/orders/{Id}", Answer("pagbank/order-pix-waiting")), Pending),
            WholeRefund = new Exchange(
                gateway => gateway.On("GET", $"/orders/{Id}", paid).On("POST", $"/charges/{Payment}/cancel", Answer("pagbank/charge-refunded-whole").With("id", Payment)),
                Refunded),
            PartRefund = new Exchange(
                gateway => gateway.On("GET", $"/orders/{Id}", paid).On("POST", $"/charges/{Payment}/cancel", Answer("pagbank/charge-refunded-in-part").With("id", Payment)),
                Refunded,
                """{"amount":{"value":500,"currency":"BRL"}}"""),
            Cancel = new Exchange(
                gateway => gateway.On("GET", $"/orders/{Id}", paid).On("POST", $"/charges/{Payment}/cancel", Answer("pagbank/charge-refunded-whole").With("id", Payment)),
                Canceled),
        };

        static Exchange Order(string answer, PaymentStatus status) => new(gateway => gateway.On("POST", "/orders", Answer($"pagbank/{answer}")), status);
    }

    private static GatewayContract CieloV3()
    {
        const string Id = "660589f1-1076-4c8e-80fd-b001942f8915";
        var pix = Answer("cielo/sale-pix").With("Payment.PaymentId", Id);
        var read = Answer("cielo/sale-pix-paid").With("Payment.PaymentId", Id).With("Payment.Status", 12);
        var refund = Answer("cielo/sale-pix-refund-scheduled");

        return new GatewayContract("cielo@3.0", gateway => new CieloV3Provider(
            new CieloClient(gateway.Client(CieloDefaults.BaseUrl), CieloDefaults.QueryBaseUrl),
            TestMapperFactory.Create(),
            new CieloOptions { MerchantId = "id", MerchantKey = "key", BoletoProvider = "BancoDoBrasil3" }))
        {
            ReadsThePixCode = false,
            Creates =
            [
                (Pix, Id, Sale(pix, Pending)),
                (Boleto, "fffd9823-cf74-4d0b-b112-e3e4a477ca0e", Sale(Answer("cielo/sale-boleto"), Pending)),
                (CreditCard, "2fee214f-5b35-4eef-bf9a-f34a48b664d1", Sale(Answer("cielo/sale-credit"), Paid)),
                (DebitCard, "b85bc2ba-c322-41ca-ad43-a306bf816b43", Sale(Answer("cielo/sale-debit"), Paid)),
            ],
            Read = new Exchange(gateway => gateway.On("GET", $"/1/sales/{Id}", read), Pending),
            WholeRefund = new Exchange(gateway => gateway.On("PUT", $"/1/sales/{Id}/void", refund), Processing),
            PartRefund = new Exchange(gateway => gateway.On("PUT", $"/1/sales/{Id}/void", refund), Processing, "?amount=500"),
            Cancel = new Exchange(gateway => gateway.On("PUT", $"/1/sales/{Id}/void", Answer("cielo/sale-voided")), Canceled),
        };

        static Exchange Sale(DocumentedAnswer answer, PaymentStatus status) => new(gateway => gateway.On("POST", "/1/sales/", answer), status);
    }

    private static GatewayContract AsaasV3()
    {
        const string Id = "pay_080225913252";
        var payment = Answer("asaas/payment").With("refunds", null).With("creditCard", null);
        var pix = payment.With("billingType", "PIX");
        var refunded = Answer("asaas/payment-refunded").With("status", "RECEIVED");

        return new GatewayContract("asaas@v3", gateway => new AsaasV3Provider(new AsaasV3Client(gateway.Client(AsaasDefaults.BaseUrl)), TestMapperFactory.Create()))
        {
            Creates =
            [
                (Pix, Id, Payment(pix, Pending)),
                (Boleto, Id, Payment(payment.With("billingType", "BOLETO"), Pending)),
                (CreditCard, Id, Payment(Answer("asaas/payment").With("refunds", null).With("billingType", "CREDIT_CARD").With("status", "CONFIRMED"), Paid)),
            ],
            Read = new Exchange(gateway => Details(gateway).On("GET", $"/v3/payments/{Id}", pix), Pending),
            WholeRefund = new Exchange(gateway => gateway.On("POST", $"/v3/payments/{Id}/refund", refunded.With("status", "REFUNDED").With("refunds[0].value", 129.9)), Refunded),
            PartRefund = new Exchange(gateway => gateway.On("POST", $"/v3/payments/{Id}/refund", refunded.With("refunds[0].value", 5)), Refunded, "\"value\":5"),
            Cancel = new Exchange(gateway => gateway.On("DELETE", $"/v3/payments/{Id}", Answer("asaas/payment-deleted").With("id", Id)), Canceled),
        };

        static Exchange Payment(DocumentedAnswer answer, PaymentStatus status)
            => new(gateway => Details(gateway).On("POST", "/v3/customers", Answer("asaas/customer")).On("POST", "/v3/payments", answer), status);

        static DocumentedGateway Details(DocumentedGateway gateway) => gateway
            .On("GET", $"/v3/payments/{Id}/pixQrCode", Answer("asaas/pix-qr-code"))
            .On("GET", $"/v3/payments/{Id}/identificationField", Answer("asaas/boleto-line"));
    }

    private static GatewayContract EfiPix()
    {
        const string Id = "7978c0c97ea847e78e8849634473c1f1";
        var charge = Answer("efi-pix/cob");
        var paid = Answer("efi-pix/cob-paid").With("txid", Id);
        var refund = Answer("efi-pix/devolucao");

        return new GatewayContract("efi@pix", gateway =>
        {
            var http = gateway.On("POST", "/oauth/token", Answer("efi-pix/token")).Client(EfiDefaults.PixBaseUrl);
            return new EfiPixProvider(new EfiPixClient(http, new EfiTokenProvider(http, "id", "secret", EfiDefaults.PixTokenPath)), TestMapperFactory.Create(), "71cdf9ba-c695-4e3c-b010-abb521a3f1be");
        })
        {
            Creates = [(Pix, Id, new Exchange(gateway => gateway.On("PUT", "/v2/cob/*", charge).On("GET", "/v2/loc/789/qrcode", Answer("efi-pix/qr-code")), Pending))],
            Read = new Exchange(gateway => gateway.On("GET", $"/v2/cob/{Id}", charge), Pending),
            WholeRefund = new Exchange(gateway => gateway.On("GET", $"/v2/cob/{Id}", paid).On("PUT", "/v2/pix/E12345678202009091221kkkkkkkkkkk/devolucao/*", refund), Processing, "\"valor\":\"110.00\""),
            PartRefund = new Exchange(gateway => gateway.On("GET", $"/v2/cob/{Id}", paid).On("PUT", "/v2/pix/E12345678202009091221kkkkkkkkkkk/devolucao/*", refund.With("valor", "5.00").With("status", "DEVOLVIDO")), Refunded, "\"valor\":\"5.00\""),
        };
    }

    private static GatewayContract EfiCobrancas()
    {
        const string Id = "1234567";
        var boleto = Answer("efi-cobrancas/charge-boleto").With("data.charge_id", 1234567);
        var read = Answer("efi-cobrancas/charge-boleto-read");

        return new GatewayContract("efi@cobrancas", gateway =>
        {
            var http = gateway.On("POST", "/v1/authorize", Answer("efi-pix/token")).Client(EfiDefaults.CobrancasBaseUrl);
            return new EfiCobrancasProvider(new EfiCobrancasClient(http, new EfiTokenProvider(http, "id", "secret", EfiDefaults.CobrancasTokenPath)), TestMapperFactory.Create());
        })
        {
            Creates =
            [
                (Boleto, Id, new Exchange(gateway => gateway.On("POST", "/v1/charge/one-step", boleto), Pending)),
                (CreditCard, "511823", new Exchange(gateway => gateway.On("POST", "/v1/charge/one-step", Answer("efi-cobrancas/charge-card")), Authorized)),
            ],
            Read = new Exchange(gateway => gateway.On("GET", $"/v1/charge/{Id}", read), Pending),
            WholeRefund = new Exchange(gateway => gateway.On("POST", $"/v1/charge/card/{Id}/refund", Answer("efi-cobrancas/charge-card-refunded")), Processing, "{}"),
            PartRefund = new Exchange(gateway => gateway.On("POST", $"/v1/charge/card/{Id}/refund", Answer("efi-cobrancas/charge-card-refunded")), Processing, "{\"amount\":500}"),
            Cancel = new Exchange(gateway => gateway.On("PUT", $"/v1/charge/{Id}/cancel", Answer("efi-cobrancas/charge-canceled")).On("GET", $"/v1/charge/{Id}", read), Canceled),
        };
    }

    private static GatewayContract AdyenV71()
    {
        const string Id = "8815658961765250";
        var refund = Answer("adyen/refund").With("paymentPspReference", Id);

        return new GatewayContract("adyen@v71", gateway => new AdyenV71Provider(new AdyenClientV71(gateway.Client(AdyenDefaults.BaseUrl)), "ADYEN_MERCHANT_ACCOUNT", AdyenApiVersion.V71, TestMapperFactory.Create()))
        {
            Creates =
            [
                (Pix, Id, Payment("payment-pix", Pending)),
                (Boleto, "881571921030827A", Payment("payment-boleto", Pending)),
                (CreditCard, "993617895204576J", Payment("payment-card", Paid)),
                (DebitCard, "993617895204576J", Payment("payment-card", Paid)),
            ],

            // Adyen finishes what it accepts later, and says so in a webhook.
            WholeRefund = new Exchange(gateway => gateway.On("POST", $"/v71/payments/{Id}/reversals", Answer("adyen/reversal").With("paymentPspReference", Id)), Processing),
            PartRefund = new Exchange(gateway => gateway.On("POST", $"/v71/payments/{Id}/refunds", refund), Processing, "\"amount\":{\"value\":500,\"currency\":\"BRL\"}"),
            Cancel = new Exchange(gateway => gateway.On("POST", $"/v71/payments/{Id}/cancels", Answer("adyen/cancel").With("paymentPspReference", Id)), Processing),
        };

        static Exchange Payment(string answer, PaymentStatus status) => new(gateway => gateway.On("POST", "/v71/payments", Answer($"adyen/{answer}")), status);
    }

    private static GatewayContract StripeV1(StripeApiVersion version)
    {
        const string Id = "pi_3MtwBwLkdIwHu7ix28a3tqPa";
        var refund = Answer("stripe/refund");

        return new GatewayContract($"stripe@{StripeDefaults.VersionString(version)}", gateway => new StripeProviderV1(new StripeClientV1(gateway.Client(StripeDefaults.BaseUrl)), version, TestMapperFactory.Create()))
        {
            Creates =
            [
                (Pix, Id, Intent("payment-intent-pix", Pending)),
                (Boleto, Id, Intent("payment-intent-boleto", Pending)),
                (CreditCard, Id, Intent("payment-intent-card", Paid)),
                (DebitCard, Id, new Exchange(gateway => gateway.On("POST", "/v1/payment_intents", Answer("stripe/payment-intent-card").With("latest_charge.payment_method_details.card.funding", "debit")), Paid)),
            ],
            Read = new Exchange(gateway => gateway.On("GET", $"/v1/payment_intents/{Id}", Answer("stripe/payment-intent-pix")), Pending),
            WholeRefund = new Exchange(gateway => gateway.On("POST", "/v1/refunds", refund), Refunded),
            PartRefund = new Exchange(gateway => gateway.On("POST", "/v1/refunds", refund.With("amount", 500)), Refunded, "amount=500"),
            Cancel = new Exchange(gateway => gateway.On("POST", $"/v1/payment_intents/{Id}/cancel", Answer("stripe/payment-intent-canceled")), Canceled),
        };

        static Exchange Intent(string answer, PaymentStatus status) => new(gateway => gateway.On("POST", "/v1/payment_intents", Answer($"stripe/{answer}")), status);
    }
}
