using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace LectureCompanion.LocalAI;

/// <summary>
/// The loopback API key is protected with Windows DPAPI for the current user.
/// The file is created on first start; the UI decrypts the same blob. This is a
/// local convenience guard, not a replacement for OS account isolation.
/// </summary>
public static class EngineKey
{
    public static string GetOrCreate(AiPaths paths)
    {
        paths.EnsureDirectories();
        if (File.Exists(paths.EngineKeyFile))
        {
            try
            {
                var protectedBytes = Convert.FromBase64String(File.ReadAllText(paths.EngineKeyFile).Trim());
                return Encoding.UTF8.GetString(Unprotect(protectedBytes));
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or IOException)
            {
                // A corrupt key file must be regenerated; nothing else depends on it.
            }
        }

        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var blob = Protect(Encoding.UTF8.GetBytes(key));
        var temp = paths.EngineKeyFile + ".tmp";
        File.WriteAllText(temp, Convert.ToBase64String(blob));
        File.Move(temp, paths.EngineKeyFile, overwrite: true);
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
