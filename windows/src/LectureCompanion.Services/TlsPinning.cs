using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace LectureCompanion.Services;

/// <summary>
/// TLS pinning policy shared with Android: the pin is the SHA-256 of the
/// SubjectPublicKeyInfo of any certificate presented in the handshake,
/// normally Caddy's intermediate CA. Hostname and validity are still checked;
/// only an untrusted internal root is tolerated when the pin matches.
/// </summary>
public static class TlsPinning
{
    public static string NormalizePin(string? pin) =>
        (pin ?? string.Empty)
            .Trim()
            .ToLowerInvariant()
            .Replace("sha256:", string.Empty, StringComparison.Ordinal)
            .Replace(":", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal);

    public static bool IsValidPin(string? pin)
    {
        var normalized = NormalizePin(pin);
        return normalized.Length == 64 && normalized.All(Uri.IsHexDigit);
    }

    public static string ComputeSpkiSha256(X509Certificate2 certificate) =>
        Convert.ToHexString(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()))
            .ToLowerInvariant();

    public static bool Validate(
        X509Certificate? certificate,
        X509Chain? chain,
        SslPolicyErrors errors,
        string expectedPin)
    {
        if (certificate is not X509Certificate2 leaf)
        {
            return false;
        }

        var normalized = NormalizePin(expectedPin);
        if (normalized.Length != 64)
        {
            return false;
        }

        // Name mismatch and missing certificate are never tolerated.
        if ((errors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0 ||
            (errors & SslPolicyErrors.RemoteCertificateNotAvailable) != 0)
        {
            return false;
        }

        // Only an untrusted internal root may be replaced by a matching pin.
        var tolerated = SslPolicyErrors.RemoteCertificateChainErrors;
        if ((errors & ~tolerated) != 0)
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        var certificates = new List<X509Certificate2> { leaf };
        if (chain is not null)
        {
            foreach (var element in chain.ChainElements)
            {
                if (element.Certificate is { } elementCertificate &&
                    !certificates.Any(c => c.Thumbprint == elementCertificate.Thumbprint))
                {
                    certificates.Add(elementCertificate);
                }
            }
        }

        foreach (var cert in certificates)
        {
            if (now < cert.NotBefore.ToUniversalTime() || now > cert.NotAfter.ToUniversalTime())
            {
                return false;
            }
        }

        return certificates.Any(cert =>
            ComputeSpkiSha256(cert).Equals(normalized, StringComparison.OrdinalIgnoreCase));
    }
}
