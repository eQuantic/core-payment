using System.Text.RegularExpressions;
using eQuantic.Payment.Tests.Contract;

namespace eQuantic.Payment.Tests;

/// <summary>
/// A developer copies a gateway's name from a README into <c>eQuanticPayment:Default</c>, and a wrong one stops their
/// application. So the READMEs list exactly the names and versions the packages register.
/// </summary>
public partial class GatewayNamesInTheDocsTests
{
    public static TheoryData<string, string> Packages => new()
    {
        { "eQuantic.Payment.Adyen", "adyen" },
        { "eQuantic.Payment.Asaas", "asaas" },
        { "eQuantic.Payment.Cielo", "cielo" },
        { "eQuantic.Payment.Efi", "efi" },
        { "eQuantic.Payment.MercadoPago", "mercadopago" },
        { "eQuantic.Payment.PagSeguro", "pagseguro" },
        { "eQuantic.Payment.Pagarme", "pagarme" },
        { "eQuantic.Payment.Stripe", "stripe" },
    };

    [Fact]
    public void The_core_packages_readme_lists_every_gateway_at_every_version()
        => Assert.Equal(Registered(), NamedInTables("eQuantic.Payment"));

    [Theory]
    [MemberData(nameof(Packages))]
    public void Each_gateways_readme_lists_its_own_versions(string package, string name)
    {
        var own = Registered().Where(key => key.StartsWith($"{name}@", StringComparison.Ordinal)).ToArray();

        Assert.NotEmpty(own);
        Assert.Equal(own, NamedInTables(package));
        Assert.Contains($"eQuanticPayment__Default={name}`", Readme(package), StringComparison.Ordinal);
    }

    // The contract suite fails while a provider in the packages has no entry, so its names are all there are.
    private static string[] Registered() => [.. Gateways.All.Select(gateway => gateway.Name).Order(StringComparer.Ordinal)];

    private static string[] NamedInTables(string package) =>
    [
        .. Readme(package).Split('\n')
            .Where(line => line.StartsWith('|'))
            .SelectMany(line => Key().Matches(line))
            .Select(match => match.Groups[1].Value)
            .Order(StringComparer.Ordinal),
    ];

    private static string Readme(string package)
        => File.ReadAllText(Path.Combine(WorkflowSectionTests.RepositoryRoot(), "src", package, "README.md"));

    [GeneratedRegex("`([a-z]+@[^`]+)`")]
    private static partial Regex Key();
}
