using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace LectureCompanion.Core.Infrastructure;

internal sealed class WindowsLocalAiKeyProvider : ILocalAiKeyProvider
{
    public string? Read(string root)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();
        var path = Path.Combine(root, "engine.key");
        return File.Exists(path) ? Encoding.UTF8.GetString(Unprotect(Convert.FromBase64String(File.ReadAllText(path).Trim()))) : null;
    }

    public string GetForEngine(string root)
    {
        if (Read(root) is { } existing)
        {
            if (!LocalAiKeys.IsValid(existing))
                throw new InvalidDataException("Cheia Windows LocalAI nu este validă.");
            return existing;
        }

        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var target = Path.Combine(root, "engine.key");
        var temporary = Path.Combine(root, $".engine-key-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, Convert.ToBase64String(Protect(Encoding.UTF8.GetBytes(key))));
            File.Move(temporary, target, overwrite: false);
        }
        finally
        {
            File.Delete(temporary);
        }

        return key;
    }

    public static byte[] Protect(byte[] data)
    {
        var input = new DataBlob(data);
        var output = new DataBlob();
        try
        {
            if (!CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref output))
            {
                throw new CryptographicException(Marshal.GetLastWin32Error());
            }

            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            input.Dispose();
            if (output.Data != IntPtr.Zero)
            {
                LocalFree(output.Data);
            }
        }
    }

    public static byte[] Unprotect(byte[] data)
    {
        var input = new DataBlob(data);
        var output = new DataBlob();
        try
        {
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref output))
            {
                throw new CryptographicException(Marshal.GetLastWin32Error());
            }

            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            input.Dispose();
            if (output.Data != IntPtr.Zero)
            {
                LocalFree(output.Data);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob : IDisposable
    {
        public int Size;
        public IntPtr Data;

        public DataBlob(byte[] bytes)
        {
            Size = bytes.Length;
            Data = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, Data, bytes.Length);
        }

        public void Dispose()
        {
            if (Data != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(Data);
                Data = IntPtr.Zero;
                Size = 0;
            }
        }
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        ref DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        IntPtr description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        ref DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
