using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LectureCompanion.Core.Infrastructure;

public interface ILocalAiKeyProvider
{
    string? Read(string root);
    string GetForEngine(string root);
}

public static class LocalAiKeys
{
    public const string CredentialFileVariable = "LC_AI_CREDENTIAL_FILE";

    public static ILocalAiKeyProvider ForCurrentPlatform() =>
        OperatingSystem.IsWindows() ? new WindowsLocalAiKeyProvider() :
        OperatingSystem.IsLinux() ? new LinuxLocalAiKeyProvider(Environment.GetEnvironmentVariable(CredentialFileVariable)) :
        throw new PlatformNotSupportedException("Platforma LocalAI nu are furnizor de credențiale.");

    internal static bool IsValid(string value) =>
        value.Length == 64 && value.All(char.IsAsciiHexDigitLower);
}

public sealed class LinuxLocalAiKeyProvider(string? credentialFile) : ILocalAiKeyProvider
{
    public string? Read(string root)
    {
        if (string.IsNullOrWhiteSpace(credentialFile) || !Path.IsPathFullyQualified(credentialFile))
            throw new InvalidDataException("LC_AI_CREDENTIAL_FILE trebuie să indice un fișier privat cu cale absolută.");

        using var stream = LinuxPrivateFiles.OpenCredential(credentialFile);
        var bytes = new byte[67];
        try
        {
            var length = 0;
            while (length < bytes.Length)
            {
                var read = stream.Read(bytes.AsSpan(length));
                if (read == 0) break;
                length += read;
            }

            // Accept a single optional LF or CRLF from a provisioned text file.
            if (length is 65 or 66 && bytes[length - 1] == (byte)'\n')
            {
                length--;
                if (length == 65 && bytes[length - 1] == (byte)'\r') length--;
            }
            if (length == 64)
            {
                var key = System.Text.Encoding.ASCII.GetString(bytes, 0, length);
                if (LocalAiKeys.IsValid(key))
                    return key;
            }
            throw new InvalidDataException("Credențiala Linux LocalAI nu are formatul cerut.");
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public string GetForEngine(string root) => Read(root)!;
}

public static class LinuxPrivateFiles
{
    private const int NoFollow = 0x20000;
    private const int DirectoryOnly = 0x10000;
    private const int CloseOnExec = 0x80000;
    private const int NonBlocking = 0x800;
    private const int EmptyPath = 0x1000;
    private const int NoFollowStat = 0x100;
    private const int CurrentDirectory = -100;
    private const uint ModeAndUser = 0x2 | 0x8;
    private const ushort TypeMask = 0xf000;
    private const ushort DirectoryType = 0x4000;
    private const ushort RegularType = 0x8000;
    private const ushort OtherPermissions = 0x3f;
    private const UnixFileMode PrivateDirectory =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static void EnsureStateDirectory(string path)
    {
        if (!OperatingSystem.IsLinux())
        {
            Directory.CreateDirectory(path);
            return;
        }

        // Check the existing chain before creation as well as after it.
        RejectLinksInExistingChain(path);
        Directory.CreateDirectory(path, PrivateDirectory);
        RejectLinksInExistingChain(path);
        var mode = Inspect(CurrentDirectory, path, NoFollowStat);
        if ((mode.Mode & TypeMask) != DirectoryType || (mode.Mode & OtherPermissions) != 0 ||
            mode.User != EffectiveUser())
            throw new UnauthorizedAccessException("Directorul de stare Linux LocalAI trebuie să fie privat și deținut de utilizatorul serviciului.");
    }

    public static bool IsWithinDirectory(string root, string path)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path));
        if (relative is "." or ".." || Path.IsPathRooted(relative) ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return false;

        try
        {
            // Check every component, not just the leaf. The root must be protected against untrusted writes.
            RejectLinksInExistingChain(path, requireExisting: false);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static FileStream OpenCredential(string path)
    {
        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException();
        var normalized = Path.GetFullPath(path);
        if (!string.Equals(path, normalized, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Calea credențialei Linux trebuie să fie canonică.");
        var handle = OpenWithoutLinks(normalized);
        var fd = handle.DangerousGetHandle().ToInt32();
        try
        {
            var info = Inspect(fd, "", EmptyPath);
            if ((info.Mode & TypeMask) != RegularType || (info.Mode & 0x7f) != 0 ||
                info.User != EffectiveUser())
                throw new UnauthorizedAccessException("Credențiala Linux trebuie să fie un fișier regulat, cu acces privat.");

            return new FileStream(handle, FileAccess.Read);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static SafeFileHandle OpenWithoutLinks(string path)
    {
        static SafeFileHandle Checked(int fd) => fd < 0
            ? throw new UnauthorizedAccessException("Fișierul privat al credențialei Linux nu poate fi deschis.")
            : new SafeFileHandle((IntPtr)fd, ownsHandle: true);

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            throw new UnauthorizedAccessException("Calea credențialei nu este un fișier.");
        var directory = Checked(Open("/", DirectoryOnly | CloseOnExec));
        try
        {
            foreach (var part in parts[..^1])
            {
                var next = Checked(OpenAt(directory.DangerousGetHandle().ToInt32(), part,
                    DirectoryOnly | NoFollow | CloseOnExec));
                directory.Dispose();
                directory = next;
            }
            return Checked(OpenAt(directory.DangerousGetHandle().ToInt32(), parts[^1],
                NoFollow | CloseOnExec | NonBlocking));
        }
        finally
        {
            directory.Dispose();
        }
    }

    public static void CheckStateFile(string path)
    {
        if (!OperatingSystem.IsLinux())
            return;
        RejectLinksInExistingChain(path);
        if (!File.Exists(path) && !Directory.Exists(path))
            return;
        var mode = Inspect(CurrentDirectory, path, NoFollowStat);
        if ((mode.Mode & TypeMask) != RegularType || mode.User != EffectiveUser())
            throw new UnauthorizedAccessException("Fișierul de stare Linux LocalAI nu are tipul sau proprietarul cerut.");
    }

    private static void RejectLinksInExistingChain(string path, bool requireExisting = false)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full)!;
        var current = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (new FileInfo(current).LinkTarget is not null)
                throw new UnauthorizedAccessException("Legăturile simbolice nu sunt permise pentru datele locale protejate.");
            if (!Path.Exists(current))
            {
                if (requireExisting)
                    throw new UnauthorizedAccessException("Calea credențialei Linux nu există.");
                break;
            }
        }
    }

    private static FileStatus Inspect(int fd, string path, int flags)
    {
        if (Stat(fd, path, flags, ModeAndUser, out var status) != 0 || (status.Mask & ModeAndUser) != ModeAndUser)
            throw new UnauthorizedAccessException("Nu s-au putut verifica permisiunile Linux.");
        return status;
    }

    // Linux statx has the same UAPI layout on the supported Linux architectures.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct FileStatus
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(20)] public uint User;
        [FieldOffset(28)] public ushort Mode;
    }

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "openat", SetLastError = true)]
    private static extern int OpenAt(int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags);

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Stat(int fd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, out FileStatus status);

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint EffectiveUser();
}
