using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>Every answer the references show, read by the operation that gets it.</summary>
public class DocumentedAnswerTests
{
    public static TheoryData<string> EveryAnswer => new(DocumentedAnswer.Names());

    [Theory]
    [MemberData(nameof(EveryAnswer))]
    public async Task It_names_its_page_and_is_read_without_an_exception(string name)
    {
        var answer = DocumentedAnswer.Read(name);
        var folder = name.Split('/')[0];
        var gateway = new DocumentedGateway();
        if (folder == "efi-pix" && answer.Call == "refund")
        {
            // Efí refunds a payment, which only the paid charge names.
            gateway.On("GET", "/v2/cob/*", DocumentedAnswer.Read("efi-pix/cob-paid"));
        }

        foreach (var verb in new[] { "GET", "POST", "PUT", "DELETE" })
        {
            gateway.OnAnything(verb, answer);
        }

        Assert.StartsWith("https://", answer.Page, StringComparison.Ordinal);

        var provider = ProviderOf(folder, gateway);
        switch (answer.Call)
        {
            case "refund":
                AssertAnswered(await provider.Refunds.CreateAsync(new RefundRequest { ChargeId = "123456" }));
                break;
            case "cancel":
                AssertAnswered(await provider.Charges.CancelAsync("123456"));
                break;
            case "capture":
                AssertAnswered(await provider.Charges.CaptureAsync("123456", Money.Brl(150)));
                break;
            case "read":
                AssertAnswered(await provider.Charges.GetAsync("123456"));
                break;
            case "customer":
                AssertAnswered(await provider.Customers.GetAsync("123456"));
                break;
            case "create":
                var method = name.Contains("pix") ? PaymentMethodType.Pix : name.Contains("boleto") ? PaymentMethodType.Boleto : name.Contains("debit") ? PaymentMethodType.DebitCard : PaymentMethodType.CreditCard;
                AssertAnswered(await provider.Charges.CreateAsync(TestCharge.Of(folder == "efi-pix" ? PaymentMethodType.Pix : method)));
                break;
            default:
                // A token, a QR code or a line is asked for on the way to a charge: the contract suite reads those.
                Assert.Contains(answer.Call, new[] { "token", "qr-code", "line" });
                break;
        }
    }

    private static IPaymentProvider ProviderOf(string folder, DocumentedGateway gateway) => Gateways.All
        .First(contract => contract.Name.StartsWith(folder switch
        {
            "mercadopago-payments" => "mercadopago@payments",
            "mercadopago-orders" => "mercadopago@orders",
            "pagarme-v4" => "pagarme@v4",
            "pagarme-v5" => "pagarme@v5",
            "pagbank" => "pagseguro@",
            "efi-pix" => "efi@pix",
            "efi-cobrancas" => "efi@cobrancas",
            _ => folder + "@",
        }, StringComparison.Ordinal))
        .Build(gateway);

    /// <summary>A success carries what was read. A failure has to be the gateway's own, not one of reading it.</summary>
    private static void AssertAnswered<T>(PaymentResponse<T> response)
    {
        Assert.True(response.Success ? response.Data is not null : !string.IsNullOrWhiteSpace(response.Error?.Message));
        Assert.NotNull(response.RawResponse);
    }
}
