using eQuantic.Payment.Abstractions;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Stripe;
using eQuantic.Payment.Stripe.V1;
using eQuantic.Payment.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Payment.Tests;

/// <summary>
/// What the provider sends at each Endive version, checked against Stripe's schema for that version (stripe-mock) rather
/// than against what the other tests expect. A card charged from a token is not here: those schemas have no <c>card</c>
/// among <c>payment_method_data[type]</c>'s values, at any version, so Stripe's test mode answers for it instead
/// (<see cref="StripeTestModeTests"/>).
/// </summary>
public class StripeEndiveSchemaTests(StripeMock stripe) : IClassFixture<StripeMock>
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private static readonly StripeApiVersion[] Endive = [StripeApiVersion.V2026_09_30_Endive, StripeApiVersion.V2026_12_16_Endive];

    private static readonly string[] Kinds =
        [StripeIntents.SavedCard, StripeIntents.BrowserCard, StripeIntents.Pix, StripeIntents.Boleto, StripeIntents.MbWay, StripeIntents.Multibanco];

    public static IEnumerable<object[]> Versions => Endive.Select(version => new object[] { version });

    public static IEnumerable<object[]> Charges => Endive.SelectMany(version => Kinds.Select(kind => new object[] { version, kind }));

    /// <summary>Stripe registered the way a consumer registers it, its requests sent to that version's stripe-mock.</summary>
    private IPaymentProvider Registered(StripeApiVersion version)
    {
        var services = new ServiceCollection();
        services.AddPayments(payments => payments.AddStripe(options =>
        {
            options.ApiKey = "sk_test_123";
            options.Version = version;
            options.BaseUrl = stripe.BaseUrl(version);
        }));
        return services.BuildServiceProvider().GetRequiredService<IPaymentProviderFactory>().Get("stripe");
    }

    [Theory]
    [MemberData(nameof(Charges))]
    public async Task The_versions_schema_accepts_the_charge_built_at_it(StripeApiVersion version, string kind)
    {
        var response = await Registered(version).Charges.CreateAsync(StripeIntents.Charge(kind, Today));

        Assert.True(response.Success, response.Error?.Message);
        Assert.StartsWith("pi_", response.Data!.Id);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task The_versions_schema_accepts_the_card_setup_built_at_it(StripeApiVersion version)
    {
        var response = await Registered(version).PaymentMethods.SetupAsync(StripeIntents.CardSetup());

        Assert.True(response.Success, response.Error?.Message);
        Assert.StartsWith("seti_", response.Data!.Id);
    }

    /// <summary>The check fails where it should: the same charge, its body built at Basil, is one Endive refuses.</summary>
    [Theory]
    [MemberData(nameof(Versions))]
    public async Task The_versions_schema_refuses_the_charge_built_at_Basil(StripeApiVersion version)
    {
        var basil = new StripeProviderV1(new StripeClientV1(stripe.Http(version)), StripeApiVersion.V2025_04_30_Basil, TestMapperFactory.Create());

        var response = await basil.Charges.CreateAsync(StripeIntents.Charge(StripeIntents.SavedCard, Today));

        Assert.False(response.Success);
        Assert.Contains("additional properties are not allowed", response.Error!.Message);
    }

    /// <summary>And a request under the other version's header is refused: the schema is the header's.</summary>
    [Theory]
    [InlineData(StripeApiVersion.V2026_09_30_Endive, StripeApiVersion.V2026_12_16_Endive)]
    [InlineData(StripeApiVersion.V2026_12_16_Endive, StripeApiVersion.V2026_09_30_Endive)]
    public async Task The_versions_schema_refuses_the_other_versions_header(StripeApiVersion version, StripeApiVersion other)
    {
        using var http = stripe.Http(version);
        http.DefaultRequestHeaders.Remove("Stripe-Version");
        http.DefaultRequestHeaders.Add("Stripe-Version", StripeDefaults.StripeVersionHeader(other));

        var response = await new StripeProviderV1(new StripeClientV1(http), other, TestMapperFactory.Create())
            .Charges.CreateAsync(StripeIntents.Charge(StripeIntents.Pix, Today));

        Assert.False(response.Success);
        Assert.Contains(StripeDefaults.StripeVersionHeader(version), response.Error!.Message);
    }
}
