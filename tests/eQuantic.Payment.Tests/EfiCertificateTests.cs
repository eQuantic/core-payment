using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using eQuantic.Payment.Abstractions;
using eQuantic.Payment.DependencyInjection;
using eQuantic.Payment.Efi;
using eQuantic.Payment.Models;
using eQuantic.Payment.Tests.Contract;
using eQuantic.Payment.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace eQuantic.Payment.Tests;

/// <summary>
/// The certificate Efí's Pix API asks of every connection, as the configuration gives it: over real TLS, to a server that
/// takes no connection without one.
/// </summary>
[Collection(Deployment.TheEnvironment)]
public sealed class EfiCertificateTests : IDisposable
{
    private const string Password = " a password with spaces ";
    private static readonly byte[] Plain = TestCertificate.Create("efi");
    private static readonly byte[] Protected = TestCertificate.Create("efi", Password);

    private readonly Deployment _deployment = new();

    [Theory]
    [InlineData("a file")]
    [InlineData("a file with a password")]
    [InlineData("a text")]
    [InlineData("a text with a password")]
    [InlineData("a text in lines, as a terminal prints it")]
    public async Task Every_connection_presents_the_certificate_configured(string given)
    {
        var file = Path.Combine(_deployment.Folder, "efi.p12");
        var content = given.Contains("password", StringComparison.Ordinal) ? Protected : Plain;
        await File.WriteAllBytesAsync(file, content);
        var settings = new JsonObject
        {
            [given.StartsWith("a file", StringComparison.Ordinal) ? "Path" : "Base64"] = given switch
            {
                "a file" or "a file with a password" => file,
                "a text in lines, as a terminal prints it" => Convert.ToBase64String(content, Base64FormattingOptions.InsertLineBreaks) + "\n",
                _ => Convert.ToBase64String(content),
            },
            ["Password"] = content == Protected ? Password : null,
        };
        await using var server = new MutualTlsServer(Answering());
        using var application = await StartAsync(settings, server);

        var response = await application.Services.GetRequiredService<IPaymentProviderFactory>().Get("efi")
            .Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));

        Assert.True(response.Success, response.Error?.Message);
        var expected = content == Protected ? TestCertificate.Thumbprint(content, Password) : TestCertificate.Thumbprint(content);
        Assert.Contains(server.Requests, request => request.Path == "/oauth/token");
        Assert.Contains(server.Requests, request => request.Path.StartsWith("/v2/cob/", StringComparison.Ordinal));
        Assert.All(server.Requests, request => Assert.Equal(expected, request.Certificate));
    }

    /// <summary>What the test above rests on: this server takes nobody without a certificate.</summary>
    [Fact]
    public async Task The_server_of_these_tests_refuses_a_connection_with_no_certificate()
    {
        await using var server = new MutualTlsServer(Answering());
        using var handler = new SocketsHttpHandler();
        Trust(handler, server);
        using var client = new HttpClient(handler);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsync(new Uri($"{server.Address}oauth/token"), null));

        Assert.Empty(server.Requests);
    }

    [Theory]
    [InlineData("missing file", "'eQuanticPayment:Efi:Certificate:Path' names a file that is not there")]
    [InlineData("folder", "'eQuanticPayment:Efi:Certificate:Path' names a file that is not there")]
    [InlineData("file of another kind", "'eQuanticPayment:Efi:Certificate:Path' is not a PKCS #12 certificate")]
    [InlineData("file with a wrong password", "'eQuanticPayment:Efi:Certificate:Path' is not a PKCS #12 certificate (.p12 or .pfx) that 'eQuanticPayment:Efi:Certificate:Password'")]
    [InlineData("file with its password missing", "'eQuanticPayment:Efi:Certificate:Path' is not a PKCS #12 certificate")]
    [InlineData("file without its key", "'eQuanticPayment:Efi:Certificate:Path' is a certificate without its private key.")]
    [InlineData("text of another kind", "'eQuanticPayment:Efi:Certificate:Base64' takes the content of a PKCS #12 file")]
    [InlineData("text of something else", "'eQuanticPayment:Efi:Certificate:Base64' is not a PKCS #12 certificate")]
    [InlineData("text without its key", "'eQuanticPayment:Efi:Certificate:Base64' is a certificate without its private key.")]
    [InlineData("both", "'eQuanticPayment:Efi:Certificate:Path' and 'eQuanticPayment:Efi:Certificate:Base64' are both given.")]
    [InlineData("neither", "lacks 'eQuanticPayment:Efi:Certificate'.")]
    public async Task A_certificate_that_cannot_be_used_stops_the_start(string wrong, string says)
    {
        const string WrongPassword = "the-wrong-password-9f2c";
        var file = Path.Combine(_deployment.Folder, "a-telling-name-7b1d.p12");
        await File.WriteAllBytesAsync(file, wrong switch
        {
            "file of another kind" => "a-telling-text-3e8a"u8.ToArray(),
            "file with a wrong password" or "file with its password missing" => Protected,
            "file without its key" => TestCertificate.WithoutItsKey("efi"),
            _ => Plain,
        });
        var text = wrong switch
        {
            "text of another kind" => "a-telling-text-3e8a",
            "text of something else" => Convert.ToBase64String("a-telling-text-3e8a"u8),
            "text without its key" => Convert.ToBase64String(TestCertificate.WithoutItsKey("efi")),
            "both" => Convert.ToBase64String(Plain),
            _ => null,
        };
        var path = wrong switch
        {
            "missing file" => $"{file}.old",
            "folder" => _deployment.Folder,
            "both" => file,
            _ when wrong.StartsWith("file", StringComparison.Ordinal) => file,
            _ => null,
        };

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync(new JsonObject
        {
            ["Path"] = path,
            ["Base64"] = text,
            ["Password"] = wrong == "file with a wrong password" ? WrongPassword : null,
        }));

        Assert.Contains(says, error.Message, StringComparison.Ordinal);
        foreach (var written in new[] { error.ToString(), _deployment.Log.Text })
        {
            Assert.All(
                new[] { path, text, WrongPassword, "a-telling" }.OfType<string>(),
                value => Assert.DoesNotContain(value, written.Replace(AppContext.BaseDirectory, string.Empty, StringComparison.Ordinal), StringComparison.Ordinal));
        }
    }

    /// <summary>Two products at Efí, each with credentials of its own, where only one of them takes the certificate.</summary>
    [Fact]
    public async Task The_other_api_needs_no_certificate_and_reads_none()
    {
        _deployment.Settings(ConfiguredGateways.File("Efi", new JsonArray(
            ConfiguredGateways.Required("efi@pix"),
            new JsonObject
            {
                ["Version"] = "cobrancas",
                ["ClientId"] = "id",
                ["ClientSecret"] = "secret",
                ["Certificate"] = new JsonObject { ["Path"] = "/not/there.p12" },
            })));

        using var application = await _deployment.StartAsync(services => services.AddPayments(payments => payments.AddEfi()));

        Assert.Equal(["efi@pix", "efi@cobrancas"], application.Services.GetRequiredService<IPaymentProviderFactory>().GetRegistered().Select(provider => provider.Key));
    }

    /// <summary>A certificate given in code goes on being presented, also when the configuration has the other API's options.</summary>
    [Fact]
    public async Task The_codes_certificate_is_presented_beside_a_configured_version()
    {
        await using var server = new MutualTlsServer(Answering());
        _deployment.Settings("""{ "eQuanticPayment": { "Efi": { "Version": "cobrancas", "ClientId": "id", "ClientSecret": "secret" } } }""");
        using var application = await _deployment.StartAsync(services => Trust(
            services.AddPayments(payments => payments
                .AddEfi(o =>
                {
                    o.ClientId = "id";
                    o.ClientSecret = "secret";
                    o.PixKey = "key";
                    o.BaseUrl = server.Address;
                    o.Certificate = X509CertificateLoader.LoadPkcs12(Plain, null);
                })
                .AddEfi()),
            server));

        var response = await application.Services.GetRequiredService<IPaymentProviderFactory>().Get("efi", "pix")
            .Charges.CreateAsync(TestCharge.Of(PaymentMethodType.Pix));

        Assert.True(response.Success, response.Error?.Message);
        Assert.All(server.Requests, request => Assert.Equal(TestCertificate.Thumbprint(Plain), request.Certificate));
    }

    public void Dispose() => _deployment.Dispose();

    private static DocumentedGateway Answering()
    {
        var gateway = new DocumentedGateway().On("POST", "/oauth/token", DocumentedAnswer.Read("efi-pix/token"));
        Gateways.Named("efi@pix").Creates[0].Exchange.Answers(gateway);
        return gateway;
    }

    private Task<IHost> StartAsync(JsonObject certificate, MutualTlsServer? server = null)
    {
        _deployment.Settings(ConfiguredGateways.File("Efi", new JsonObject
        {
            ["ClientId"] = "id",
            ["ClientSecret"] = "secret",
            ["PixKey"] = "71cdf9ba-c695-4e3c-b010-abb521a3f1be",
            ["BaseUrl"] = server?.Address,
            ["Certificate"] = certificate,
        }));
        return _deployment.StartAsync(services => Trust(services.AddPayments(payments => payments.AddEfi()), server));
    }

    /// <summary>Has Efí's clients take the server's certificate, which no authority signed. What they present is not touched.</summary>
    private static void Trust(IServiceCollection services, MutualTlsServer? server)
    {
        if (server is null)
        {
            return;
        }

        foreach (var name in new[] { EfiDefaults.PixTokenHttpClientName, EfiDefaults.PixApiHttpClientName })
        {
            services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler((handler, _) => Trust(handler, server));
        }
    }

    private static void Trust(HttpMessageHandler handler, MutualTlsServer server)
    {
        if (handler is SocketsHttpHandler sockets)
        {
            sockets.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) => server.IsMine(certificate);
        }
        else
        {
            ((HttpClientHandler)handler).ServerCertificateCustomValidationCallback = (_, certificate, _, _) => server.IsMine(certificate);
        }
    }
}
