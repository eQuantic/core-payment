using System.Text.Json.Nodes;
using eQuantic.Payment.Adyen;
using eQuantic.Payment.Asaas;
using eQuantic.Payment.Cielo;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Efi;
using eQuantic.Payment.MercadoPago;
using eQuantic.Payment.Pagarme;
using eQuantic.Payment.PagSeguro;
using eQuantic.Payment.Stripe;
using eQuantic.Payment.Tests.Contract;
using eQuantic.Payment.Tests.Fakes;

namespace eQuantic.Payment.Tests;

/// <summary>The settings each gateway needs, for the tests of every one of them.</summary>
internal static class ConfiguredGateways
{
    private static readonly string Certificate = Convert.ToBase64String(TestCertificate.Create("efi"));

    /// <summary>The code of an application that knows every gateway and gives the options of none.</summary>
    public static void All(PaymentBuilder payments) => payments
        .AddPagarme()
        .AddStripe()
        .AddMercadoPago()
        .AddPagSeguro()
        .AddCielo()
        .AddAdyen()
        .AddAsaas()
        .AddEfi();

    /// <summary>Every gateway at every version, as <c>name@version</c>. The contract suite fails while one is not there.</summary>
    public static TheoryData<string> Keys => [.. Gateways.All.Select(gateway => gateway.Name)];

    /// <summary>The name of a gateway's section.</summary>
    public static string Section(string key) => key.Split('@')[0] switch
    {
        "pagarme" => "Pagarme",
        "stripe" => "Stripe",
        "mercadopago" => "MercadoPago",
        "pagseguro" => "PagSeguro",
        "cielo" => "Cielo",
        "adyen" => "Adyen",
        "asaas" => "Asaas",
        "efi" => "Efi",
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "A gateway with no section here."),
    };

    /// <summary>What a gateway cannot do without, and nothing else.</summary>
    public static JsonObject Required(string key) => key switch
    {
        "efi@cobrancas" => new JsonObject { ["ClientId"] = "id", ["ClientSecret"] = "secret" },
        "efi@pix" => new JsonObject
        {
            ["ClientId"] = "id",
            ["ClientSecret"] = "secret",
            ["PixKey"] = "71cdf9ba-c695-4e3c-b010-abb521a3f1be",
            ["Certificate"] = new JsonObject { ["Base64"] = Certificate },
        },
        _ => Section(key) switch
        {
            "MercadoPago" => new JsonObject { ["AccessToken"] = "key" },
            "PagSeguro" => new JsonObject { ["Token"] = "key" },
            "Cielo" => new JsonObject { ["MerchantId"] = "id", ["MerchantKey"] = "key" },
            "Adyen" => new JsonObject { ["ApiKey"] = "key", ["MerchantAccount"] = "ADYEN_MERCHANT_ACCOUNT" },
            _ => new JsonObject { ["ApiKey"] = "key" },
        },
    };

    /// <summary>A settings file with one gateway's section.</summary>
    public static string File(string section, JsonNode settings)
        => new JsonObject { ["eQuanticPayment"] = new JsonObject { [section] = settings } }.ToJsonString();
}
