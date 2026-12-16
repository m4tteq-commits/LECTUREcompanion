namespace LectureCompanion.Server.Infrastructure;

/// <summary>
/// Operational settings. Every value comes from configuration or environment;
/// no host, port, token, or path is compiled into the application.
/// </summary>
public sealed class ServerOptions
{
    public const string ProtocolVersion = "1";

    public string AdminToken { get; init; } = "";
    public string AiHostDeviceId { get; init; } = "";
    public string BlobRoot { get; init; } = "";
    public long MaxBlobBytes { get; init; } = 4L * 1024 * 1024 * 1024;
    public long QuotaBytes { get; init; }
    public int MaxChunkBytes { get; init; } = 8 * 1024 * 1024;
    public int MaxPushOps { get; init; } = 500;
    public string PublicUrl { get; init; } = "";
    public string TlsCaSpkiSha256 { get; init; } = "";
    public int PairingCodeTtlSeconds { get; init; } = 600;
    public int RedeemRateLimitPerTenMinutes { get; init; } = 5;
    public int PushRateLimitPerMinute { get; init; } = 60;
    public string ServerVersion { get; init; } = "0.3.0";

    public static readonly string[] DefaultDeviceScopes =
    [
        "sync:read",
        "sync:write",
        "blob:read",
        "blob:write",
    ];

    public static readonly string[] AllowedScopes =
    [
        "sync:read",
        "sync:write",
        "blob:read",
        "blob:write",
        "ai:submit",
        "ai:read",
        "ai:cancel",
        "ai:lease",
        "ai:heartbeat",
        "ai:report",
        "ai:complete",
    ];

    public static ServerOptions FromConfiguration(IConfiguration configuration)
    {
        var blobRoot = configuration["Storage:BlobRoot"];
        if (string.IsNullOrWhiteSpace(blobRoot))
        {
            blobRoot = Path.Combine(AppContext.BaseDirectory, "data", "blobs");
        }

        return new ServerOptions
        {
            AdminToken = configuration["LC_ADMIN_TOKEN"]
                         ?? configuration["Admin:Token"]
                         ?? "",
            BlobRoot = blobRoot,
            AiHostDeviceId = (configuration["AiQueue:HostDeviceId"] ?? "").Trim(),
            MaxBlobBytes = ReadLong(configuration, "Storage:MaxBlobBytes", 4L * 1024 * 1024 * 1024),
            QuotaBytes = ReadLong(configuration, "Storage:QuotaBytes", 0),
            MaxChunkBytes = ReadInt(configuration, "Storage:MaxChunkBytes", 8 * 1024 * 1024),
            MaxPushOps = ReadInt(configuration, "Sync:MaxPushOps", 500),
            PublicUrl = (configuration["LC_PUBLIC_URL"] ?? configuration["PublicUrl"] ?? "").TrimEnd('/'),
            TlsCaSpkiSha256 = NormalizePin(
                configuration["LC_TLS_CA_SPKI_SHA256"] ?? configuration["Tls:CaSpkiSha256"] ?? ""),
            PairingCodeTtlSeconds = ReadInt(configuration, "Pairing:CodeTtlSeconds", 600),
            RedeemRateLimitPerTenMinutes = ReadInt(configuration, "Pairing:RedeemRateLimitPerTenMinutes", 5),
            PushRateLimitPerMinute = ReadInt(configuration, "Sync:PushRateLimitPerMinute", 60),
        };
    }

    private static int ReadInt(IConfiguration configuration, string key, int fallback) =>
        int.TryParse(configuration[key], out var value) && value > 0 ? value : fallback;

    private static long ReadLong(IConfiguration configuration, string key, long fallback) =>
        long.TryParse(configuration[key], out var value) && value > 0 ? value : fallback;

    private static string NormalizePin(string value)
    {
        var pin = value.Trim();
        if (pin.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase))
        {
            pin = pin["SHA256:".Length..];
        }

        return pin.Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();
    }
}
