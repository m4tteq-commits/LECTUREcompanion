namespace LectureCompanion.Server.Auth;

public sealed record AuthenticatedDevice(string Id, string Name, string[] Scopes)
{
    public const string HttpContextKey = "lecturecompanion.device";
}

public static class HttpContextDeviceExtensions
{
    public static AuthenticatedDevice? GetAuthenticatedDevice(this HttpContext context) =>
        context.Items.TryGetValue(AuthenticatedDevice.HttpContextKey, out var value)
            ? value as AuthenticatedDevice
            : null;
}
