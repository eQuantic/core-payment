using eQuantic.Payment.Abstractions;
using eQuantic.Payment.Models;
using eQuantic.Payment.Models.Requests;
using eQuantic.Payment.Models.Results;
using eQuantic.Payment.Tests.Fakes;
using Xunit;

namespace eQuantic.Payment.Tests.Contract;

/// <summary>What the tests of one gateway share: its provider, answering with what its reference shows.</summary>
public abstract class GatewayTest(string name)
{
    private readonly GatewayContract _contract = Gateways.Named(name);

    /// <summary>The gateway of this test, which records what it is sent.</summary>
    protected DocumentedGateway Gateway { get; } = new();

    protected IPaymentProvider Provider => _provider ??= _contract.Build(Gateway);

    private IPaymentProvider? _provider;

    protected static DocumentedAnswer Answer(string name) => DocumentedAnswer.Read(name);

    /// <summary>Creates a charge the gateway answers as its reference shows, and returns what it was sent.</summary>
    protected async Task<SentRequest> Sent(CreateChargeRequest request)
    {
        _contract.Creates.First(create => create.Method == request.Method).Exchange.Answers(Gateway);
        var response = await Provider.Charges.CreateAsync(request);

        Assert.True(response.Success, response.Error?.Message);
        return Gateway.Sent.Last(sent => sent.Method != "GET");
    }

    /// <summary>The charge has to be refused for what it lacks, naming it, before anything is sent.</summary>
    protected async Task AssertMissing(CreateChargeRequest request, string part)
    {
        var response = await Provider.Charges.CreateAsync(request);

        AssertRefused(response, MissingPaymentData.Code, part);
        Assert.Empty(Gateway.Sent);
    }

    protected static void AssertRefused<T>(PaymentResponse<T> response, string code, string named)
    {
        Assert.False(response.Success);
        Assert.Equal(code, response.Error!.Code);
        Assert.Contains(named, response.Error.Message, StringComparison.Ordinal);
    }

    protected async Task<Refund> Refunded(string chargeId, Money? amount = null)
    {
        var response = await Provider.Refunds.CreateAsync(new RefundRequest { ChargeId = chargeId, Amount = amount });

        Assert.True(response.Success, response.Error?.Message);
        return response.Data!;
    }

    protected async Task<Charge> Read(string chargeId)
    {
        var response = await Provider.Charges.GetAsync(chargeId);

        Assert.True(response.Success, response.Error?.Message);
        return response.Data!;
    }
}
