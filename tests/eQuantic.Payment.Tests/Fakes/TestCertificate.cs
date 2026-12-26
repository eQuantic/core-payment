using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace eQuantic.Payment.Tests.Fakes;

/// <summary>Certificates made for a test, as the PKCS #12 content Efí gives and .NET exports.</summary>
internal static class TestCertificate
{
    /// <summary>One for a client or for a server on this machine, with its private key and with no password.</summary>
    public static byte[] Create(string name, string? password = null)
    {
        using var key = RSA.Create(2048);
        using var certificate = Sign(name, key);
        return certificate.Export(X509ContentType.Pkcs12, password);
    }

    /// <summary>One that lost its private key on the way.</summary>
    public static byte[] WithoutItsKey(string name)
    {
        using var key = RSA.Create(2048);
        using var certificate = Sign(name, key);
        using var part = X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert));
        return part.Export(X509ContentType.Pkcs12);
    }

    public static string Thumbprint(byte[] content, string? password = null)
    {
        using var certificate = X509CertificateLoader.LoadPkcs12(content, password);
        return certificate.Thumbprint;
    }

    private static X509Certificate2 Sign(string name, RSA key)
    {
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }
}
