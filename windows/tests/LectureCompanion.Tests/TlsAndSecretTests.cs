using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using LectureCompanion.Services;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class TlsPinningTests
{
    [Fact]
    public void Pin_matches_the_certificate_spki()
    {
        using var cert = SelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var pin = TlsPinning.ComputeSpkiSha256(cert);

        Assert.True(TlsPinning.IsValidPin(pin));
        Assert.True(TlsPinning.Validate(
            cert,
            null,
            SslPolicyErrors.RemoteCertificateChainErrors,
            pin));
        Assert.True(TlsPinning.Validate(
            cert,
            null,
            SslPolicyErrors.RemoteCertificateChainErrors,
            $"SHA256:{InsertColons(pin)}"));
    }

    [Fact]
    public void Wrong_pin_and_name_mismatch_are_rejected()
    {
        using var cert = SelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var wrong = new string('a', 64);

        Assert.False(TlsPinning.Validate(cert, null, SslPolicyErrors.RemoteCertificateChainErrors, wrong));
        Assert.False(TlsPinning.Validate(
            cert,
            null,
            SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch,
            TlsPinning.ComputeSpkiSha256(cert)));
        Assert.False(TlsPinning.Validate(
            cert,
            null,
            SslPolicyErrors.RemoteCertificateNotAvailable,
            TlsPinning.ComputeSpkiSha256(cert)));
    }

    [Fact]
    public void Expired_certificate_is_rejected_even_with_matching_pin()
    {
        using var cert = SelfSigned(DateTimeOffset.UtcNow.AddDays(-10), DateTimeOffset.UtcNow.AddDays(-1));

        Assert.False(TlsPinning.Validate(
            cert,
            null,
            SslPolicyErrors.RemoteCertificateChainErrors,
            TlsPinning.ComputeSpkiSha256(cert)));
    }

    [Fact]
    public void Pin_normalization_accepts_hex_only()
    {
        Assert.Equal("ab12", TlsPinning.NormalizePin(" SHA256:AB:12 "));
        Assert.False(TlsPinning.IsValidPin("base64+/=="));
        Assert.False(TlsPinning.IsValidPin(new string('a', 63)));
    }

    private static X509Certificate2 SelfSigned(DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=localhost",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(notBefore, notAfter);
    }

    private static string InsertColons(string value) =>
        string.Join(':', Enumerable.Range(0, value.Length / 2)
            .Select(i => value.Substring(i * 2, 2)));
}

public sealed class DpapiSecretStoreTests : IDisposable
{
    private readonly TestPaths _paths = new();

    [Fact]
    public async Task Roundtrip_keeps_plaintext_out_of_the_file()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // DPAPI is Windows-only; the Windows suite runs it.
        }

        var store = new DpapiSecretStore(_paths);
        const string secret = "device-token-value-that-must-not-leak";

        await store.SaveAsync("device-token", secret);
        var loaded = await store.LoadAsync("device-token");
        var file = Path.Combine(_paths.SecretsDirectory, "device-token.bin");
        var bytes = await File.ReadAllBytesAsync(file);

        Assert.Equal(secret, loaded);
        Assert.DoesNotContain(secret, System.Text.Encoding.UTF8.GetString(bytes));
        Assert.DoesNotContain(secret, System.Text.Encoding.ASCII.GetString(bytes));
        Assert.StartsWith("LC1\n", System.Text.Encoding.ASCII.GetString(bytes));
    }

    [Fact]
    public async Task Wrong_name_delete_and_tamper_are_handled()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new DpapiSecretStore(_paths);
        await store.SaveAsync("pairing-secret", "secret");
        Assert.Null(await store.LoadAsync("other-name"));

        var file = Path.Combine(_paths.SecretsDirectory, "pairing-secret.bin");
        var bytes = await File.ReadAllBytesAsync(file);
        bytes[^1] ^= 0xFF;
        await File.WriteAllBytesAsync(file, bytes);
        Assert.Null(await store.LoadAsync("pairing-secret"));

        await store.DeleteAsync("pairing-secret");
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task Invalid_names_are_rejected()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new DpapiSecretStore(_paths);
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync("../escape", "x"));
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync("UPPER", "x"));
    }

    public void Dispose() => _paths.Dispose();
}
