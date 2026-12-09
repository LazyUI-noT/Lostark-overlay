using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.App.Platform;

/// <summary>This install's 서포터 확인 key (support-proof.plan.md, decision 4): 32 random bytes kept in proof.key under
/// %LOCALAPPDATA%\GaugeOverlay, protected with DPAPI for the Windows user (CryptProtectData), made on first use. Null when it can't
/// be read or made: nothing is proven then (B). Thread-safe.</summary>
public static partial class ProofKey
{
    static readonly Lazy<byte[]?> _key = new(Load);

    public static byte[]? Key => Demo ?? _key.Value;

    /// <summary>Demo only (`--records-proof`): a throwaway key, so no proof.key is made for a screenshot.</summary>
    public static byte[]? Demo { get; set; }

    static string Path => System.IO.Path.Combine(AppPaths.Machine, "proof.key");   // this PC's, never moved (DataLayout.MachineFiles)

    static byte[]? Load()
    {
        try
        {
            // A file that doesn't unprotect (cut short, another Windows user, a reset password): a new key; its proofs go to B.
            if (File.Exists(Path) && Unprotect(File.ReadAllBytes(Path)) is { Length: 32 } saved) return saved;
            byte[] key = RandomNumberGenerator.GetBytes(32);
            Directory.CreateDirectory(AppPaths.Machine);
            string temp = Path + ".tmp";
            File.WriteAllBytes(temp, Protect(key) ?? throw new IOException("CryptProtectData failed"));
            File.Move(temp, Path, overwrite: true);   // whole or not at all
            return key;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            System.Diagnostics.Trace.WriteLine($"[proof] no key: {e.Message}");
            return null;
        }
    }

    static byte[]? Protect(byte[] data) => Crypt(data, protect: true);
    static byte[]? Unprotect(byte[] data) => Crypt(data, protect: false);

    static unsafe byte[]? Crypt(byte[] data, bool protect)
    {
        fixed (byte* p = data)
        {
            var input = new Blob { Size = data.Length, Data = (IntPtr)p };
            bool ok = protect ? CryptProtectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
            if (!ok) return null;
            try
            {
                var bytes = new byte[output.Size];
                Marshal.Copy(output.Data, bytes, 0, output.Size);
                return bytes;
            }
            finally { LocalFree(output.Data); }
        }
    }

    const int UiForbidden = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct Blob { public int Size; public IntPtr Data; }

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptProtectData(ref Blob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(ref Blob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr LocalFree(IntPtr mem);
}
