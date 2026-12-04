using System.Security.Cryptography;
using System.Text;

namespace LectureCompanion.Server.Infrastructure;

public static class Secrets
{
    private const string PairingAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    public static string RandomToken(int byteCount = 32) =>
        Base64UrlEncode(RandomNumberGenerator.GetBytes(byteCount));

    public static string Sha256Hex(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    /// <summary>Compares two secrets without leaking their length through timing.</summary>
    public static bool FixedEquals(string left, string right)
    {
        var leftHash = SHA256.HashData(Encoding.UTF8.GetBytes(left));
        var rightHash = SHA256.HashData(Encoding.UTF8.GetBytes(right));
        return CryptographicOperations.FixedTimeEquals(leftHash, rightHash);
    }

    /// <summary>Compares a plaintext value with a stored lowercase SHA-256 hex digest.</summary>
    public static bool HashEquals(string value, string expectedHash)
    {
        byte[] expected;
        try
        {
            expected = Convert.FromHexString(expectedHash);
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public static string NewPairingCode()
    {
        var chars = new char[8];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = PairingAlphabet[RandomNumberGenerator.GetInt32(PairingAlphabet.Length)];
        }

        var value = new string(chars);
        return $"{value[..4]}-{value[4..]}";
    }

    public static string NormalizePairingCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return "";
        }

        var builder = new StringBuilder(code.Length);
        foreach (var ch in code)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToUpperInvariant(ch));
            }
        }

        return builder.ToString();
    }

    public static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string? TokenPrefix(string token) =>
        token.Length >= 8 ? token[..8] : token;
}
