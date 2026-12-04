namespace LectureCompanion.Core.Domain;

public enum AiProfile
{
    Efficient = 0,
    Balanced = 1,
    Quality = 2,
}

public enum AppLanguage
{
    Romanian = 0,
    English = 1,
}

public enum ThemePreference
{
    System = 0,
    Dark = 1,
    Light = 2,
}

public sealed record AppSettings
{
    public string ServerUrl { get; init; } = string.Empty;
    public int ServerPort { get; init; } = 18443;
    public string TlsCaPin { get; init; } = string.Empty;
    public AppLanguage Language { get; init; } = AppLanguage.Romanian;
    public ThemePreference Theme { get; init; } = ThemePreference.System;
    /// <summary>Empty means the default application media directory.</summary>
    public string MediaDirectory { get; init; } = string.Empty;
    public string StoragePath { get; init; } = string.Empty;
    public AiProfile AiProfile { get; init; } = AiProfile.Balanced;
    /// <summary>Empty means %LOCALAPPDATA%\LectureCompanion\LocalAI.</summary>
    public string AiRootDirectory { get; init; } = string.Empty;
    public bool OfflineOnly { get; init; }
    public bool AutomaticSync { get; init; } = true;
    public bool SyncOnWifiOnly { get; init; } = true;
    public bool ServerReadableDisclosureAccepted { get; init; } = true;
    /// <summary>Optional LLM override for chat/voice; empty uses the efficient profile.</summary>
    public string ChatModelId { get; init; } = string.Empty;
    public bool VoiceHandsFree { get; init; }
    /// <summary>0..1 playback volume for the local voice assistant.</summary>
    public double VoiceVolume { get; init; } = 0.8;
    public bool VoiceBargeIn { get; init; }
    /// <summary>Piper voice directory name, e.g. ro_RO/mihai/medium.</summary>
    public string TtsVoice { get; init; } = "ro_RO/mihai/medium";
    /// <summary>Empty auto-detects piper.exe next to the AI root or on PATH.</summary>
    public string PiperExecutablePath { get; init; } = string.Empty;
}

public abstract record ServerAddressResult
{
    public sealed record Valid(string BaseUrl, string Host, int Port, bool Secure) : ServerAddressResult;

    public sealed record Invalid(string Reason) : ServerAddressResult;
}

public static class ServerAddressParser
{
    private static readonly char[] HexLikeHostInvalid = { ' ', '\t', '"', '\'' };

    public static ServerAddressResult Parse(string? raw)
    {
        var input = (raw ?? string.Empty).Trim();
        if (input.Length == 0)
        {
            return new ServerAddressResult.Invalid("Adresa serverului este goală.");
        }

        if (input.IndexOfAny(HexLikeHostInvalid) >= 0)
        {
            return new ServerAddressResult.Invalid("Adresa conține caractere nepermise.");
        }

        var withScheme = input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                         input.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? input
            : "https://" + input;

        var secure = withScheme.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        var withoutScheme = withScheme[(withScheme.IndexOf("://", StringComparison.Ordinal) + 3)..];
        var authority = withoutScheme.Split('/', 2)[0];
        if (authority.Length == 0)
        {
            return new ServerAddressResult.Invalid("Lipsește numele serverului.");
        }

        var host = authority;
        var portText = string.Empty;
        var colon = authority.LastIndexOf(':');
        if (colon > 0)
        {
            host = authority[..colon];
            portText = authority[(colon + 1)..];
        }

        var port = secure ? 443 : 80;
        if (portText.Length > 0 && (!int.TryParse(portText, out port) || port is < 1 or > 65535))
        {
            return new ServerAddressResult.Invalid("Portul nu este valid.");
        }

        if (host.Length == 0 ||
            host.StartsWith('.') ||
            host.EndsWith('.') ||
            host.Contains("..", StringComparison.Ordinal) ||
            host.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-')))
        {
            return new ServerAddressResult.Invalid("Numele serverului nu este valid.");
        }

        if (host == "0.0.0.0")
        {
            return new ServerAddressResult.Invalid("Adresa 0.0.0.0 nu este o adresă de server.");
        }

        var scheme = secure ? "https" : "http";
        var defaultPort = secure ? 443 : 80;
        var portPart = port == defaultPort ? string.Empty : $":{port}";
        return new ServerAddressResult.Valid($"{scheme}://{host}{portPart}", host, port, secure);
    }

    /// <summary>Combines a parsed base URL with an explicit port setting.</summary>
    public static string WithPort(string baseUrl, int port)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return string.Empty;
        }

        var uri = new Uri(baseUrl);
        var builder = new UriBuilder(uri) { Port = port };
        return builder.Uri.GetLeftPart(UriPartial.Authority);
    }
}
