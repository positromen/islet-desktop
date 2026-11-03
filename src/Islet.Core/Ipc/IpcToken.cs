using System.Security.Cryptography;

namespace Islet.Core.Ipc;

// Shared with isletctl by source link.

/// <summary>
/// ADR-002: a random per-install token, stored DPAPI-protected (current user) in
/// %LOCALAPPDATA%\Islet\ipc.token. isletctl must present it on every request.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class IpcToken
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Islet", "ipc.token");

    /// <summary>Reads the token, creating it on first use (Islet side).</summary>
    public static string LoadOrCreate(string path)
    {
        if (Load(path) is { } existing)
        {
            return existing;
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, Protect(token));
        File.Move(temp, path, overwrite: true);
        return token;
    }

    /// <summary>Reads the token, or null if Islet never ran or the file isn't ours (isletctl side).</summary>
    public static string? Load(string path)
    {
        try
        {
            return File.Exists(path) ? Unprotect(File.ReadAllBytes(path)) : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static byte[] Protect(string token) =>
        ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(token), Entropy, DataProtectionScope.CurrentUser);

    private static string Unprotect(byte[] data) =>
        System.Text.Encoding.UTF8.GetString(ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser));

    private static readonly byte[] Entropy = "Islet.ipc.v1"u8.ToArray();
}
