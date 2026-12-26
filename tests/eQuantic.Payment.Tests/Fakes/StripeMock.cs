using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using eQuantic.Payment.Stripe;

namespace eQuantic.Payment.Tests.Fakes;

/// <summary>
/// stripe-mock in a container for each Endive version: Stripe's own check of a request's parameters, against the OpenAPI
/// schema of that version. Both refuse <c>payment_method_types</c> on PaymentIntents and SetupIntents, and a request whose
/// <c>Stripe-Version</c> is not their schema's (<c>-strict-version-check</c>). The schema is what the tests check against,
/// so what fixes it is pinned: v0.208.0 (2026-12-15) bundles 2026-09-30.endive, and 2026-12-16.endive, which no
/// stripe-mock bundles yet, is the document Stripe published for it.
/// </summary>
public sealed class StripeMock : IAsyncLifetime
{
    public const string Image = "stripe/stripe-mock:v0.208.0";

    private const string ApiKey = "sk_test_123";
    private const ushort Port = 12111;
    private const string SchemaPath = "/december.json";

    /// <summary>2026-12-16.endive in Stripe's repository, at the commit that published it, and that file's hash.</summary>
    private const string DecemberSchema = "https://raw.githubusercontent.com/stripe/openapi/900f92cf551018fb93f1151eb710e43f2442c529/latest/openapi.spec3.json";
    private const string DecemberSchemaSha256 = "7f66515eac9a601c2f225668e855618191ee680aee6a711c33dfeed5e5b62777";

    private readonly Dictionary<StripeApiVersion, IContainer> _containers = [];

    /// <summary>
    /// The address of the stripe-mock that checks against <paramref name="version"/>'s schema, for
    /// <see cref="StripeOptions.BaseUrl"/>.
    /// </summary>
    public string BaseUrl(StripeApiVersion version) =>
        $"http://{_containers[version].Hostname}:{_containers[version].GetMappedPublicPort(Port)}/v1/";

    /// <summary>A client for that stripe-mock, authenticated and pinned to <paramref name="version"/> as Stripe's clients are.</summary>
    public HttpClient Http(StripeApiVersion version) => new()
    {
        BaseAddress = new Uri(BaseUrl(version)),
        DefaultRequestHeaders =
        {
            { "Stripe-Version", StripeDefaults.StripeVersionHeader(version) },
            { "Authorization", new AuthenticationHeaderValue("Bearer", ApiKey).ToString() },
        },
    };

    public async Task InitializeAsync()
    {
        _containers[StripeApiVersion.V2026_09_30_Endive] = Container("2026-09-30.endive").Build();
        _containers[StripeApiVersion.V2026_12_16_Endive] = Container("2026-12-16.endive", "-spec", SchemaPath)
            .WithResourceMapping(await DecemberSchemaAsync(), SchemaPath)
            .Build();

        await Task.WhenAll(_containers.Values.Select(container => container.StartAsync()));
    }

    public Task DisposeAsync() => Task.WhenAll(_containers.Values.Select(container => container.DisposeAsync().AsTask()));

    /// <summary>
    /// A stripe-mock ready once it answers under <paramref name="header"/>, its schema's own version and not the one the
    /// provider pins, which is what the tests check. One that never does is an error, not an endless wait.
    /// </summary>
    private static ContainerBuilder Container(string header, params string[] arguments) => new ContainerBuilder(Image)
        .WithCommand([.. arguments, "-strict-version-check"])
        .WithPortBinding(Port, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(
            request => request
                .ForPort(Port)
                .ForPath("/v1/customers")
                .WithHeader("Stripe-Version", header)
                .WithHeader("Authorization", $"Bearer {ApiKey}"),
            wait => wait.WithTimeout(TimeSpan.FromMinutes(1))));

    /// <summary>December's schema as Stripe published it, then as stripe-mock can read it.</summary>
    private static async Task<byte[]> DecemberSchemaAsync()
    {
        using var http = new HttpClient();
        var document = await http.GetByteArrayAsync(DecemberSchema);

        var hash = Convert.ToHexStringLower(SHA256.HashData(document));
        if (hash != DecemberSchemaSha256)
        {
            throw new InvalidOperationException($"{DecemberSchema} is not the document these tests were written against: its SHA-256 is {hash}.");
        }

        var schema = JsonNode.Parse(document)!;
        ReadableByStripeMock(schema);
        return JsonSerializer.SerializeToUtf8Bytes(schema);
    }

    /// <summary>
    /// stripe-mock reads a schema's <c>anyOf</c> and stops at its <c>oneOf</c>, which only the document's v2 API uses, so
    /// the one becomes the other: the v1 API, the only one the provider calls, is untouched. The <c>oneOf</c> of an
    /// <c>x-expansionResources</c> is another thing, which stripe-mock reads to answer an expanded field, and stays.
    /// </summary>
    private static void ReadableByStripeMock(JsonNode? node, string? name = null)
    {
        if (node is JsonArray items)
        {
            foreach (var item in items)
            {
                ReadableByStripeMock(item);
            }
        }
        else if (node is JsonObject schema)
        {
            if (name != "x-expansionResources" && schema.Remove("oneOf", out var alternatives))
            {
                schema["anyOf"] = alternatives;
            }

            foreach (var (key, value) in schema)
            {
                ReadableByStripeMock(value, key);
            }
        }
    }
}
