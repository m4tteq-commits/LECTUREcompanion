using System.Text;
using System.Text.Json;

namespace LectureCompanion.Server.Infrastructure;

public static class JsonPayload
{
    public const int MaxEntityBytes = 1024 * 1024;

    public static bool TryReadObject(JsonElement? element, out string raw, out JsonElement clone, out string? error)
    {
        raw = "";
        clone = default;
        error = null;

        if (element is null || element.Value.ValueKind != JsonValueKind.Object)
        {
            error = "payload must be a JSON object";
            return false;
        }

        raw = element.Value.GetRawText();
        if (Encoding.UTF8.GetByteCount(raw) > MaxEntityBytes)
        {
            error = $"payload exceeds {MaxEntityBytes} bytes";
            return false;
        }

        clone = element.Value.Clone();
        return true;
    }

    public static JsonElement? FromRaw(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        using var document = JsonDocument.Parse(raw);
        return document.RootElement.Clone();
    }
}
