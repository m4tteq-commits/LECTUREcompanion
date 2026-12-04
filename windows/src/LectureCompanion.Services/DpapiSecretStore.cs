using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LectureCompanion.Services;

public interface ISecretStore
{
    bool IsAvailable { get; }
    Task SaveAsync(string name, string secret, CancellationToken ct = default);
    Task<string?> LoadAsync(string name, CancellationToken ct = default);
    Task DeleteAsync(string name, CancellationToken ct = default);
}

/// <summary>
/// Stores device tokens and pairing secrets encrypted with Windows DPAPI
/// (current user scope). Only ciphertext is written to disk; the plaintext
/// never appears in settings.json or logs.
/// </summary>
public sealed partial class DpapiSecretStore(IAppPaths paths) : ISecretStore
{
    private const string Prefix = "LC1\n";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("LectureCompanion.Secret.v1");
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsAvailable => OperatingSystem.IsWindows();

    public async Task SaveAsync(string name, string secret, CancellationToken ct = default)
    {
        EnsureAvailable();
        ValidateName(name);
        if (string.IsNullOrEmpty(secret))
        {
            throw new ArgumentException("Secretul nu poate fi gol.", nameof(secret));
        }

        var encrypted = Protect(Encoding.UTF8.GetBytes(secret));
        var payload = Encoding.ASCII.GetBytes(Prefix + Convert.ToBase64String(encrypted));
        paths.EnsureDirectories();
        var target = PathFor(name);
        var temp = target + ".tmp";

        await _gate.WaitAsync(ct);
        try
        {
            await File.WriteAllBytesAsync(temp, payload, ct);
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string?> LoadAsync(string name, CancellationToken ct = default)
    {
        ValidateName(name);
        var target = PathFor(name);
        if (!File.Exists(target))
        {
            return null;
        }

        EnsureAvailable();
        byte[] file;
        await _gate.WaitAsync(ct);
        try
        {
            file = await File.ReadAllBytesAsync(target, ct);
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            var text = Encoding.ASCII.GetString(file);
            if (!text.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return null;
            }

            var encrypted = Convert.FromBase64String(text[Prefix.Length..]);
            var plain = Unprotect(encrypted);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or Win32Exception)
        {
            // A damaged or foreign file is treated as absent, never as a crash.
            return null;
        }
    }

    public Task DeleteAsync(string name, CancellationToken ct = default)
    {
        ValidateName(name);
        var target = PathFor(name);
        if (File.Exists(target))
        {
            File.Delete(target);
        }

        return Task.CompletedTask;
    }

    private string PathFor(string name)
    {
        paths.EnsureDirectories();
        return Path.Combine(paths.SecretsDirectory, name + ".bin");
    }

    private void EnsureAvailable()
    {
        if (!IsAvailable)
        {
            throw new PlatformNotSupportedException("DPAPI este disponibil doar pe Windows.");
        }
    }

    private static void ValidateName(string name)
    {
        if (!SecretNamePattern().IsMatch(name))
        {
            throw new ArgumentException("Nume de secret invalid.", nameof(name));
        }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,39}$", RegexOptions.CultureInvariant)]
    private static partial Regex SecretNamePattern();

    private static byte[] Protect(byte[] plain)
    {
        var input = ToBlob(plain);
        var entropy = ToBlob(Entropy);
        try
        {
            if (!CryptProtectData(
                    ref input,
                    "LectureCompanion",
                    ref entropy,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    0,
                    out var output))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                return FromBlob(output);
            }
            finally
            {
                if (output.pbData != IntPtr.Zero)
                {
                    LocalFree(output.pbData);
                }
            }
        }
        finally
        {
            FreeBlob(input);
            FreeBlob(entropy);
        }
    }

    private static byte[] Unprotect(byte[] encrypted)
    {
        var input = ToBlob(encrypted);
        var entropy = ToBlob(Entropy);
        try
        {
            if (!CryptUnprotectData(
                    ref input,
                    IntPtr.Zero,
                    ref entropy,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    0,
                    out var output))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                return FromBlob(output);
            }
            finally
            {
                if (output.pbData != IntPtr.Zero)
                {
                    LocalFree(output.pbData);
                }
            }
        }
        finally
        {
            FreeBlob(input);
            FreeBlob(entropy);
        }
    }

    private static DATA_BLOB ToBlob(byte[] data)
    {
        var pointer = Marshal.AllocHGlobal(data.Length);
        Marshal.Copy(data, 0, pointer, data.Length);
        return new DATA_BLOB { cbData = data.Length, pbData = pointer };
    }

    private static byte[] FromBlob(DATA_BLOB blob)
    {
        var result = new byte[blob.cbData];
        Marshal.Copy(blob.pbData, result, 0, blob.cbData);
        return result;
    }

    private static void FreeBlob(DATA_BLOB blob)
    {
        if (blob.pbData != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(blob.pbData);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DATA_BLOB pDataIn,
        string? szDataDescr,
        ref DATA_BLOB pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DATA_BLOB pDataIn,
        IntPtr ppszDataDescr,
        ref DATA_BLOB pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
