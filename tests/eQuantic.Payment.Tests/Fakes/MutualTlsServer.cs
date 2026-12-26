using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace eQuantic.Payment.Tests.Fakes;

/// <summary>
/// A server on this machine that takes a connection only from a client that presents a certificate, as Efí's Pix API
/// does. What a request is answered is what a <see cref="DocumentedGateway"/> says.
/// </summary>
internal sealed class MutualTlsServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly X509Certificate2 _certificate = X509CertificateLoader.LoadPkcs12(TestCertificate.Create("localhost"), null);
    private readonly HttpMessageInvoker _answers;
    private readonly Task _accepting;

    public MutualTlsServer(DocumentedGateway gateway)
    {
        _answers = new HttpMessageInvoker(gateway, disposeHandler: false);
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public string Address => $"https://localhost:{((IPEndPoint)_listener.LocalEndpoint).Port}/";

    /// <summary>The path of every request, with the thumbprint of the certificate its connection presented.</summary>
    public ConcurrentQueue<(string Path, string Certificate)> Requests { get; } = new();

    /// <summary>Whether a certificate a client is shown is this server's, which no authority signed.</summary>
    public bool IsMine(X509Certificate? certificate) => certificate?.GetCertHashString() == _certificate.Thumbprint;

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _accepting;
        _answers.Dispose();
        _certificate.Dispose();
        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        var connections = new List<Task>();
        try
        {
            while (true)
            {
                connections.Add(ServeAsync(await _listener.AcceptTcpClientAsync(_stop.Token)));
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException)
        {
            await Task.WhenAll(connections);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                await using var stream = new SslStream(client.GetStream());
                await stream.AuthenticateAsServerAsync(
                    new SslServerAuthenticationOptions
                    {
                        ServerCertificate = _certificate,
                        ClientCertificateRequired = true,
                        RemoteCertificateValidationCallback = (_, certificate, _, _) => certificate is not null,
                    },
                    _stop.Token);
                var presented = stream.RemoteCertificate!.GetCertHashString();
                while (await ReadAsync(stream) is { } request)
                {
                    using (request)
                    {
                        Requests.Enqueue((request.RequestUri!.AbsolutePath, presented));
                        using var response = await _answers.SendAsync(request, _stop.Token);
                        var body = await response.Content.ReadAsByteArrayAsync(_stop.Token);
                        await stream.WriteAsync(
                            Encoding.ASCII.GetBytes($"HTTP/1.1 {(int)response.StatusCode} -\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\n\r\n"),
                            _stop.Token);
                        await stream.WriteAsync(body, _stop.Token);
                    }
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException or AuthenticationException)
            {
                // The client left, or presented no certificate: it finds out by itself, and its test says so.
            }
        }
    }

    private async Task<HttpRequestMessage?> ReadAsync(Stream stream)
    {
        var head = new StringBuilder();
        var one = new byte[1];
        while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            if (await stream.ReadAsync(one, _stop.Token) == 0)
            {
                return null;
            }

            head.Append((char)one[0]);
        }

        var lines = head.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var call = lines[0].Split(' ');
        var length = lines.Skip(1).Select(line => line.Split(": ", 2)).FirstOrDefault(header => header[0].Equals("Content-Length", StringComparison.OrdinalIgnoreCase));
        var body = new byte[length is null ? 0 : int.Parse(length[1])];
        await stream.ReadExactlyAsync(body, _stop.Token);
        return new HttpRequestMessage(new HttpMethod(call[0]), new Uri(new Uri(Address), call[1])) { Content = new ByteArrayContent(body) };
    }
}
