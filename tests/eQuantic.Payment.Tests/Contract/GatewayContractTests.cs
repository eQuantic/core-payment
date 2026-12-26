using System.Reflection;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Models.Results;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>
/// The promise of the package: a developer writes the calls once, and which gateway answers them is configuration. The
/// calls below are that code. Nothing in them, or in what they check, knows which gateway it is talking to.
/// </summary>
public class GatewayContractTests
{
    private static readonly Money Total = Money.Brl(150);
    private static readonly Money Part = Money.Brl(5);

    public static TheoryData<string> EveryGateway => new(Gateways.All.Select(gateway => gateway.Name));

    public static TheoryData<string, PaymentMethodType> EveryMethodOfEveryGateway
    {
        get
        {
            var data = new TheoryData<string, PaymentMethodType>();
            foreach (var gateway in Gateways.All)
            {
                foreach (var method in Enum.GetValues<PaymentMethodType>())
                {
                    data.Add(gateway.Name, method);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(EveryMethodOfEveryGateway))]
    public async Task A_charge_is_created_the_same_way_or_refused_by_name(string name, PaymentMethodType method)
    {
        var contract = Gateways.Named(name);
        var taken = contract.Creates.FirstOrDefault(create => create.Method == method);
        var gateway = new DocumentedGateway();
        taken.Exchange?.Answers(gateway);

        var response = await contract.Build(gateway).Charges.CreateAsync(Request(method), CancellationToken.None);

        if (taken.Exchange is null)
        {
            // Stripe charges MB WAY and Multibanco in euros only: a charge in reais is refused before it is sent.
            Assert.False(response.Success);
            Assert.False(string.IsNullOrWhiteSpace(response.Error!.Message));
            Assert.Empty(gateway.Sent);
            return;
        }

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal(taken.Id, response.Data!.Id);
        Assert.Equal(taken.Exchange.Status, response.Data.Status);
        Assert.Equal(method, response.Data.Method);
        AssertPayable(contract, response.Data);
    }

    [Theory]
    [MemberData(nameof(EveryGateway))]
    public async Task The_id_a_creation_returned_reads_the_same_charge(string name)
    {
        var contract = Gateways.Named(name);
        var (method, id, _) = contract.Creates[0];

        var (response, gateway) = await Run(contract, contract.Read, provider => provider.Charges.GetAsync(id, CancellationToken.None));

        if (contract.Read is null)
        {
            AssertRefused(response, gateway);
            return;
        }

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal(id, response.Data!.Id);
        Assert.Equal(method, response.Data.Method);
        Assert.Equal(contract.Read.Status, response.Data.Status);
        if (contract.ReadsThePixCode)
        {
            AssertPayable(contract, response.Data);
        }
    }

    [Theory]
    [MemberData(nameof(EveryGateway))]
    public async Task A_refund_with_no_amount_gives_the_whole_charge_back(string name)
    {
        var contract = Gateways.Named(name);
        var id = contract.Creates[0].Id;

        var (response, gateway) = await Run(contract, contract.WholeRefund, provider => provider.Refunds.CreateAsync(new RefundRequest { ChargeId = id }, CancellationToken.None));

        AssertRefund(contract.WholeRefund, id, response, gateway);
    }

    [Theory]
    [MemberData(nameof(EveryGateway))]
    public async Task A_refund_with_an_amount_gives_that_amount_back(string name)
    {
        var contract = Gateways.Named(name);
        var id = contract.Creates[0].Id;

        var (response, gateway) = await Run(contract, contract.PartRefund, provider => provider.Refunds.CreateAsync(new RefundRequest { ChargeId = id, Amount = Part }, CancellationToken.None));

        AssertRefund(contract.PartRefund, id, response, gateway);
        Assert.Equal(Part, response.Data!.Amount);
    }

    [Theory]
    [MemberData(nameof(EveryGateway))]
    public async Task A_cancel_the_gateway_took_is_a_success(string name)
    {
        var contract = Gateways.Named(name);
        var id = contract.Creates[0].Id;

        var (response, gateway) = await Run(contract, contract.Cancel, provider => provider.Charges.CancelAsync(id, CancellationToken.None));

        if (contract.Cancel is null)
        {
            AssertRefused(response, gateway);
            return;
        }

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal(id, response.Data!.Id);
        Assert.Equal(contract.Cancel.Status, response.Data.Status);
    }

    [Fact]
    public void Every_provider_in_the_packages_and_every_version_is_held_to_the_contract()
    {
        var providers = Directory
            .EnumerateFiles(AppContext.BaseDirectory, "eQuantic.Payment*.dll")
            .Where(file => !file.EndsWith("Tests.dll", StringComparison.Ordinal))
            .SelectMany(file => Assembly.LoadFrom(file).GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IPaymentProvider)))
            .ToHashSet();
        var held = Gateways.All.Select(gateway => gateway.Build(new DocumentedGateway())).ToList();

        Assert.NotEmpty(providers);
        Assert.Equal(providers.Select(type => type.Name).Order(), held.Select(provider => provider.GetType().Name).Distinct().Order());
        Assert.Equal(Gateways.All.Select(gateway => gateway.Name).Order(), held.Select(provider => provider.Info.Key).Order());
        Assert.Equal(held.Count, held.Select(provider => provider.Info.Key).Distinct().Count());
    }

    /// <summary>The one request a developer writes. It fills in what every gateway may need, and each takes its part.</summary>
    internal static CreateChargeRequest Request(PaymentMethodType method, Money? amount = null) => new()
    {
        Amount = amount ?? Total,
        Method = method,
        Customer = new CustomerRequest
        {
            Name = "Gorbadoc Oldbuck",
            Email = "buyer@example.com",
            Document = "94271564656",
            Phone = "5511999998888",
            Address = new AddressRequest
            {
                Line1 = "Avenida Paulista, 1000, Bela Vista",
                Line2 = "Sala 201",
                City = "São Paulo",
                State = "SP",
                ZipCode = "01310-100",
                Country = "BR",
            },
        },
        CustomerIpAddress = "203.0.113.7",
        ReturnUrl = "https://shop.example.com/orders/9",
        Card = method is PaymentMethodType.CreditCard or PaymentMethodType.DebitCard
            ? new CardDetails
            {
                Token = "tok_test",
                Brand = "visa",
                Authentication = new CardAuthentication { Eci = "05", Cavv = "AAABB2gHA1B5EFNjWQcDAAAAAAB=", Version = "2.2.0" },
            }
            : null,
        Description = "Order 9",
        ReferenceId = "order-9",
        IdempotencyKey = "attempt-9:create",
        AttemptedAt = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero),
    };

    private static async Task<(PaymentResponse<T> Response, DocumentedGateway Gateway)> Run<T>(
        GatewayContract contract, Exchange? exchange, Func<IPaymentProvider, Task<PaymentResponse<T>>> call)
    {
        var gateway = new DocumentedGateway();
        exchange?.Answers(gateway);
        return (await call(contract.Build(gateway)), gateway);
    }

    private static void AssertRefused<T>(PaymentResponse<T> response, DocumentedGateway gateway)
    {
        Assert.False(response.Success);
        Assert.False(string.IsNullOrWhiteSpace(response.Error!.Message));
        Assert.Empty(gateway.Sent);
    }

    private static void AssertRefund(Exchange expected, string id, PaymentResponse<Refund> response, DocumentedGateway gateway)
    {
        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal(expected.Status, response.Data!.Status);
        Assert.Contains(response.Data.Status, new[] { PaymentStatus.Refunded, PaymentStatus.Processing });
        Assert.Equal(id, response.Data.ChargeId);
        if (expected.Asks is { } asked)
        {
            Assert.Contains(asked, gateway.Sent[^1].Query + gateway.Sent[^1].Body, StringComparison.Ordinal);
        }
    }

    /// <summary>What the customer needs to pay is where the contract puts it, whatever the gateway calls it.</summary>
    private static void AssertPayable(GatewayContract contract, Charge charge)
    {
        switch (charge.Method)
        {
            case PaymentMethodType.Pix:
                Assert.False(string.IsNullOrWhiteSpace(charge.Pix?.QrCode));
                break;
            case PaymentMethodType.Boleto:
                Assert.Equal(contract.GivesTheBoletoLine, !string.IsNullOrWhiteSpace(charge.Boleto?.DigitableLine ?? charge.Boleto?.Barcode));
                Assert.False(string.IsNullOrWhiteSpace(charge.Boleto?.Url ?? charge.Boleto?.PdfUrl));
                break;
        }
    }
}
