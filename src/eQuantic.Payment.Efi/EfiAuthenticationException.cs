using System.Net;

namespace eQuantic.Payment.Efi;

/// <summary>
/// Efí refused the client id and secret, or could not say yes to them. Whoever asks <see cref="EfiTokenProvider"/> for a
/// token directly gets it; the clients answer it as any other refusal, a result with Efí's status and body.
/// </summary>
public sealed class EfiAuthenticationException(HttpStatusCode statusCode, string? rawBody)
    : HttpRequestException($"Efí refused the token request (HTTP {(int)statusCode}).", inner: null, statusCode)
{
    /// <summary>What Efí answered, which says why.</summary>
    public string? RawBody { get; } = rawBody;
}
