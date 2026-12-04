using System.Security.Cryptography;

namespace LectureCompanion.Core.Domain;

/// <summary>
/// UUIDv7 generator (RFC 9562): time-ordered identifiers for sync.
/// </summary>
public static class UuidV7
{
    public static string NewId(long? nowMillis = null)
    {
        var millis = nowMillis ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);

        bytes[0] = (byte)(millis >> 40);
        bytes[1] = (byte)(millis >> 32);
        bytes[2] = (byte)(millis >> 24);
        bytes[3] = (byte)(millis >> 16);
        bytes[4] = (byte)(millis >> 8);
        bytes[5] = (byte)millis;

        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x70);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

        return string.Create(36, bytes.ToArray(), static (span, b) =>
        {
            const string hex = "0123456789abcdef";
            var pos = 0;
            for (var i = 0; i < 16; i++)
            {
                if (i is 4 or 6 or 8 or 10) span[pos++] = '-';
                span[pos++] = hex[b[i] >> 4];
                span[pos++] = hex[b[i] & 0x0F];
            }
        });
    }
}
