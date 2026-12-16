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
    public string AsrModelId { get; init; } = string.Empty;
    public string GenerationModelId { get; init; } = string.Empty;
    public string EmbeddingModelId { get; init; } = string.Empty;
    public string TtsModelId { get; init; } = string.Empty;
    public AiComputeMode AiComputeMode { get; init; }
    public int AiGpuLayers { get; init; } = 12;
    public string CudaToolkitDirectory { get; init; } = string.Empty;
    public string WhisperCudaDirectory { get; init; } = string.Empty;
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
    private static readonly char[] HostInvalid = { ' ', '\t', '\r', '\n', '"', '\'' };

    public static ServerAddressResult Parse(string? raw)
    {
        var input = (raw ?? string.Empty).Trim();
        if (input.Length == 0)
        {
            return new ServerAddressResult.Invalid("Adresa serverului este goală.");
        }

        if (input.IndexOfAny(HostInvalid) >= 0)
        {
            return new ServerAddressResult.Invalid("Adresa conține caractere nepermise.");
        }

        var schemeSeparator = input.IndexOf("://", StringComparison.Ordinal);
        var hasExplicitScheme = schemeSeparator >= 0 && input.IndexOf('/') == schemeSeparator + 1;
        var withScheme = hasExplicitScheme ? input : "https://" + input;
        if (!Uri.TryCreate(withScheme, UriKind.Absolute, out var uri))
        {
            return new ServerAddressResult.Invalid("Adresa serverului nu este validă.");
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            return new ServerAddressResult.Invalid("Doar schemele http și https sunt permise.");
        }
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return new ServerAddressResult.Invalid("Adresa nu poate conține utilizator sau parolă.");
        }
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            return new ServerAddressResult.Invalid("Adresa nu poate conține query string sau fragment.");
        }

        var secure = uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase);
        var port = uri.IsDefaultPort
            ? (secure ? 443 : 80)
            : uri.Port;
        if (port is < 1 or > 65535)
        {
            return new ServerAddressResult.Invalid("Portul nu este valid.");
        }

        var host = uri.DnsSafeHost.Trim('[', ']');
        if (host.Length == 0)
        {
            return new ServerAddressResult.Invalid("Lipsește numele serverului.");
        }

        if (System.Net.IPAddress.TryParse(host, out var ipAddress))
        {
            if (ipAddress.Equals(System.Net.IPAddress.Any) ||
                ipAddress.Equals(System.Net.IPAddress.IPv6Any))
            {
                return new ServerAddressResult.Invalid("Adresa 0.0.0.0/:: nu este o adresă de server.");
            }
        }
        else
        {
            if (host.StartsWith('.') ||
                host.EndsWith('.') ||
                host.Contains("..", StringComparison.Ordinal) ||
                host.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-')))
            {
                return new ServerAddressResult.Invalid("Numele serverului nu este valid.");
            }
        }

        var scheme = secure ? "https" : "http";
        var defaultPort = secure ? 443 : 80;
        var portPart = port == defaultPort ? string.Empty : $":{port}";
        var authorityHost = host.Contains(':') ? $"[{host}]" : host;
        return new ServerAddressResult.Valid($"{scheme}://{authorityHost}{portPart}", host, port, secure);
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
