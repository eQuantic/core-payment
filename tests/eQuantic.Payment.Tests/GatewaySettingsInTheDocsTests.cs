using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.Tests;

/// <summary>
/// A developer copies a setting's name from a README, and a wrong one stops their application. So the READMEs list exactly
/// the settings the packages read, and every example in them is one the packages take.
/// </summary>
public partial class GatewaySettingsInTheDocsTests
{
    private static readonly string[] AllSections = ["Pagarme", "Stripe", "MercadoPago", "PagSeguro", "Cielo", "Adyen", "Asaas", "Efi"];

    public static TheoryData<string> Sections => [.. AllSections];

    [Theory]
    [MemberData(nameof(Sections))]
    public void Each_gateways_readme_lists_the_settings_it_reads(string section)
    {
        var listed = Readme($"eQuantic.Payment.{section}").Split("## Settings\n")[1].Split("\n## ")[0].Split('\n')
            .Select(line => Row().Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value);

        Assert.Equal(Read(section).Order(StringComparer.Ordinal), listed.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Sections))]
    public void The_core_packages_readme_lists_the_settings_of_each(string section)
    {
        var rows = Readme("eQuantic.Payment").Split('\n').Where(line => line.StartsWith('|') && line.Contains($"| `{section}` |", StringComparison.Ordinal)).ToArray();

        Assert.NotEmpty(rows);
        Assert.Equal(
            Read(section).Select(name => name.Split(':')[0]).Distinct().Order(StringComparer.Ordinal),
            rows.SelectMany(row => Name().Matches(row.Split($"| `{section}` |")[1])).Select(match => match.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));
    }

    public static TheoryData<string> Readmes => ["README.md", .. AllSections.Select(section => $"src/eQuantic.Payment.{section}/README.md"), "src/eQuantic.Payment/README.md"];

    [Theory]
    [MemberData(nameof(Readmes))]
    public void Every_example_has_all_its_gateways_need_and_nothing_they_do_not_take(string readme)
    {
        var text = Text(readme);
        var examples = Json().Matches(text).Select(match => match.Groups[1].Value)
            // A part of the file, as the lists are shown, or all of it.
            .Select(json => json.StartsWith('{') ? json : $$"""{ "eQuanticPayment": { {{json}} } }""")
            .ToArray();

        Assert.NotEmpty(examples);
        Assert.All(examples, json =>
        {
            Assert.NotNull(JsonNode.Parse(json)!["eQuanticPayment"]);
            var errors = Errors(json);
            // The certificate of the example is not on this machine, and Adyen's address has a part to fill in.
            Assert.DoesNotContain(errors, error => !error.Contains("names a file that is not there", StringComparison.Ordinal) && !error.Contains("Adyen:BaseUrl' takes", StringComparison.Ordinal));
        });
    }

    /// <summary>The names a gateway answers a setting that is none of its own with, the certificate's among them.</summary>
    private static IEnumerable<string> Read(string section)
    {
        foreach (var name in Names($"eQuanticPayment:{section}"))
        {
            var own = section == "Efi" && name == "Certificate" ? Names($"eQuanticPayment:{section}:{name}") : [];
            if (own.Length == 0)
            {
                yield return name;
            }

            foreach (var part in own)
            {
                yield return $"{name}:{part}";
            }
        }
    }

    private static string[] Names(string path)
    {
        var json = path.Split(':').Append("NotASetting").Reverse().Aggregate("\"x\"", (inner, name) => $"{{ \"{name}\": {inner} }}");
        var error = Assert.Single(Errors(json));
        return error.Split(", which takes ")[1].TrimEnd('.').Split(", ");
    }

    private static string[] Errors(string json)
    {
        var configuration = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();
        using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddPayments(ConfiguredGateways.All)
            .BuildServiceProvider();
        try
        {
            services.GetRequiredService<IPaymentProviderFactory>();
            return [];
        }
        catch (OptionsValidationException error)
        {
            return [.. error.Failures];
        }
    }

    private static string Readme(string package) => Text($"src/{package}/README.md");

    // Git may check the file out with Windows' line endings.
    private static string Text(string path)
        => File.ReadAllText(Path.Combine(WorkflowSectionTests.RepositoryRoot(), path)).ReplaceLineEndings("\n");

    [GeneratedRegex(@"^\| `([A-Za-z0-9:]+)` \|")]
    private static partial Regex Row();

    [GeneratedRegex("`([A-Za-z0-9]+)`")]
    private static partial Regex Name();

    [GeneratedRegex(@"```json\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex Json();
}
