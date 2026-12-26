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

        var response = await contract.Build(gateway).Charges.CreateAsync(TestCharge.Of(method), CancellationToken.None);

        if (taken.Exchange is null)
        {
            // Stripe charges MB WAY and Multibanco in euros only: a charge in reais is refused before it is sent.
            Assert.False(string.IsNullOrWhiteSpace(response.Error?.Code));
            AssertRefused(response, gateway);
            return;
        }

        Assert.True(response.Success, response.Error?.Message);
        Assert.Equal(taken.Id, response.Data!.Id);
        Assert.Equal(taken.Exchange.Status, response.Data.Status);
        Assert.Equal(method, response.Data.Method);
        AssertPayable(contract, response.Data);
    }

    /// <summary>A form or a DTO left blank is a value not given: it reaches no gateway, and hides nothing filled in beside it.</summary>
    [Theory]
    [MemberData(nameof(EveryMethodOfEveryGateway))]
    public async Task What_was_left_blank_is_what_was_not_given(string name, PaymentMethodType method)
    {
        var absent = await Sent(null);

        Assert.Equal(absent, await Sent(""));
        Assert.Equal(absent, await Sent("  "));

        async Task<IReadOnlyList<string>> Sent(string? optional)
        {
            var contract = Gateways.Named(name);
            var gateway = new DocumentedGateway();
            contract.Creates.FirstOrDefault(create => create.Method == method).Exchange?.Answers(gateway);

            var response = await contract.Build(gateway).Charges.CreateAsync(Charge(method, optional), CancellationToken.None);

            return [.. gateway.Sent.Select(sent => $"{sent.Method} {WithoutEfisOwnId(sent.Path)} {sent.Body}"), $"{response.Success} {response.Error?.Code} {response.Error?.Message}"];
        }

        // Efí's Pix is created at an address with an id made for each call.
        static string WithoutEfisOwnId(string path) => path.StartsWith("/v2/cob/", StringComparison.Ordinal) ? "/v2/cob/*" : path;

        static CreateChargeRequest Charge(PaymentMethodType method, string? optional) => new()
        {
            Amount = Money.Brl(150),
            Method = method,
            Customer = TestCharge.Customer(),
            CustomerId = optional,
            CustomerIpAddress = optional,
            ReturnUrl = optional,
            ReferenceId = "order-9",
            IdempotencyKey = "attempt-9:create",
            AttemptedAt = TestCharge.AttemptedAt,
            Card = method is not (PaymentMethodType.CreditCard or PaymentMethodType.DebitCard) ? null : new CardDetails
            {
                Token = optional,
                PaymentMethodId = optional,
                Number = "4111111111111111",
                HolderName = "GORBADOC OLDBUCK",
                ExpirationMonth = 12,
                ExpirationYear = 2030,
                Cvv = "123",
                Brand = "visa",
                Authentication = new CardAuthentication
                {
                    Id = "3ds_abc",
                    Eci = optional,
                    Cavv = optional,
                    Xid = optional,
                    DirectoryServerTransactionId = optional,
                    Version = optional,
                },
            },
        };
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

    public static TheoryData<string, string> EveryCallToEveryGateway
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var gateway in Gateways.All)
            {
                foreach (var call in Calls.Keys)
                {
                    data.Add(gateway.Name, call);
                }
            }

            return data;
        }
    }

    private static readonly Dictionary<string, Func<IPaymentProvider, PaymentMethodType, string, Task<(bool Success, PaymentError? Error)>>> Calls = new()
    {
        ["create"] = async (provider, method, _) => Outcome(await provider.Charges.CreateAsync(TestCharge.Of(method))),
        ["read"] = async (provider, _, id) => Outcome(await provider.Charges.GetAsync(id)),
        ["capture"] = async (provider, _, id) => Outcome(await provider.Charges.CaptureAsync(id, Part)),
        ["cancel"] = async (provider, _, id) => Outcome(await provider.Charges.CancelAsync(id)),
        ["refund"] = async (provider, _, id) => Outcome(await provider.Refunds.CreateAsync(new RefundRequest { ChargeId = id })),
        ["refund in part"] = async (provider, _, id) => Outcome(await provider.Refunds.CreateAsync(new RefundRequest { ChargeId = id, Amount = Part })),
    };

    private static (bool Success, PaymentError? Error) Outcome<T>(PaymentResponse<T> response) => (response.Success, response.Error);

    [Theory]
    [MemberData(nameof(EveryCallToEveryGateway))]
    public async Task What_the_gateway_refuses_is_a_failure_and_never_a_success(string name, string call)
    {
        var contract = Gateways.Named(name);
        var token = DocumentedAnswer.Read("efi-pix/token");
        var gateway = new DocumentedGateway().On("POST", "/oauth/token", token).On("POST", "/v1/authorize", token);
        var refusal = DocumentedAnswer.Refusal(422);
        foreach (var verb in new[] { "GET", "POST", "PUT", "PATCH", "DELETE" })
        {
            gateway.OnAnything(verb, refusal);
        }

        var (success, error) = await Calls[call](contract.Build(gateway), contract.Creates[0].Method, contract.Creates[0].Id);

        Assert.False(success);
        Assert.False(string.IsNullOrWhiteSpace(error!.Message));

        // Unless it was refused here, for something the gateway does not do.
        Assert.Equal(gateway.Sent.Count == 0 ? null : 422, error.HttpStatusCode);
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
                Assert.False(string.IsNullOrWhiteSpace(charge.Boleto?.Url));
                Assert.Equal(charge.Boleto!.PdfUrl ?? charge.Boleto.Url, charge.Boleto.Url);
                break;
        }
    }
}
