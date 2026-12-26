using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using eQuantic.Payment.DependencyInjection;

namespace eQuantic.Payment.Efi;

/// <summary>
/// The client certificate the configuration gives for Efí's Pix API: a PKCS #12 one, as the file Efí gives or as the
/// text of its content, for an environment that has no file to mount.
/// </summary>
internal static class EfiCertificate
{
    private const string FilePath = "Path";
    private const string Base64 = "Base64";
    private const string Password = "Password";

    /// <summary>Reads the certificate the Pix API requires, or notes why there is none.</summary>
    public static X509Certificate2? Read(ProviderSettings settings)
    {
        var certificate = settings.Section(nameof(EfiOptions.Certificate));
        var path = certificate.OptionalCredential(FilePath);
        var base64 = certificate.OptionalCredential(Base64);
        var password = certificate.OptionalCredential(Password, trim: false);

        if (path is not null && base64 is not null)
        {
            certificate.Refuse(FilePath, $"and '{certificate.Path}:{Base64}' are both given. Keep the one that has the certificate.");
            return null;
        }

        if (path is not null)
        {
            return FromFile(certificate, path, password);
        }

        if (base64 is not null)
        {
            return Load(certificate, Base64, () => Convert.FromBase64String(base64), password);
        }

        if (!certificate.IsRefused(FilePath) && !certificate.IsRefused(Base64))
        {
            settings.Missing(nameof(EfiOptions.Certificate));
        }

        return null;
    }

    /// <summary>
    /// Reads the names alone, for the Cobranças API, which takes no certificate. One given there is neither used nor an
    /// error, and does not say that the application means to use the API.
    /// </summary>
    public static void Skip(ProviderSettings settings)
    {
        var certificate = settings.Section(nameof(EfiOptions.Certificate));
        certificate.Text(FilePath);
        certificate.Text(Base64);
        certificate.Text(Password);
    }

    private static X509Certificate2? FromFile(ProviderSettings certificate, string path, string? password)
    {
        if (!File.Exists(path))
        {
            certificate.Refuse(FilePath, "names a file that is not there, or that the application may not see.");
            return null;
        }

        return Load(certificate, FilePath, () => File.ReadAllBytes(path), password);
    }

    // What .NET says of a wrong certificate names no setting, and may have the path in it, so it is left out.
    private static X509Certificate2? Load(ProviderSettings certificate, string name, Func<byte[]> read, string? password)
    {
        byte[] content;
        try
        {
            content = read();
        }
        catch (FormatException)
        {
            certificate.Refuse(name, "takes the content of a PKCS #12 file (.p12 or .pfx) as Base64 text.");
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            certificate.Refuse(name, "names a file that the application cannot read.");
            return null;
        }

        X509Certificate2 loaded;
        try
        {
            loaded = X509CertificateLoader.LoadPkcs12(content, password);
        }
        catch (CryptographicException)
        {
            certificate.Refuse(name, $"is not a PKCS #12 certificate (.p12 or .pfx) that '{certificate.Path}:{Password}', or no password when there is none, opens.");
            return null;
        }

        if (loaded.HasPrivateKey)
        {
            return loaded;
        }

        loaded.Dispose();
        certificate.Refuse(name, "is a certificate without its private key.");
        return null;
    }
}

/// <summary>
/// The certificate the connections to Efí's Pix API present when the configuration gives it. They are registered before
/// the configuration is read, so they look for it here when they are made.
/// </summary>
internal sealed class EfiPixCertificate
{
    public X509Certificate2? Value { get; set; }

    /// <summary>Has a connection present the certificate, as <see cref="HttpClientHandler.ClientCertificates"/> does.</summary>
    public void AttachTo(HttpMessageHandler handler)
    {
        if (Value is not { } certificate)
        {
            return;
        }

        if (handler is SocketsHttpHandler sockets)
        {
            // Not SslOptions.ClientCertificates, which presents nothing to a server whose list of issuers lacks this one.
            sockets.SslOptions.LocalCertificateSelectionCallback = (_, _, _, _, _) => certificate;
        }
        else if (handler is HttpClientHandler client)
        {
            client.ClientCertificates.Add(certificate);
        }
    }
}
