using System.Security.Cryptography;

namespace Islet.Core.Clipboard;

/// <summary>
/// PLT-04: clipboard payloads are sealed with AES-256-GCM before they reach the database
/// (nonce ‖ tag ‖ ciphertext). Duplicates are found by a keyed digest, so the database never holds
/// a plain hash of the content either. The 32-byte key is DPAPI-protected by the platform layer;
/// destroying it (PLT-22) makes every stored item unreadable.
/// </summary>
public sealed class ClipboardCrypto : IDisposable
{
    public const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly AesGcm _aes;
    private readonly byte[] _digestKey;

    public ClipboardCrypto(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != KeyBytes)
        {
            throw new ArgumentException("The clipboard key must be 32 bytes.", nameof(key));
        }

        _aes = new AesGcm(key, TagBytes);

        // A separate key for digests, so a digest says nothing about the encryption key.
        _digestKey = HMACSHA256.HashData(key, "islet-clipboard-digest"u8);
    }

    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(KeyBytes);

    public byte[] Seal(ReadOnlySpan<byte> plain)
    {
        var sealedBytes = new byte[NonceBytes + TagBytes + plain.Length];
        var nonce = sealedBytes.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        _aes.Encrypt(nonce, plain, sealedBytes.AsSpan(NonceBytes + TagBytes), sealedBytes.AsSpan(NonceBytes, TagBytes));
        return sealedBytes;
    }

    /// <summary>The plain bytes, or null when the data is damaged or was sealed with another key.</summary>
    public byte[]? Open(ReadOnlySpan<byte> sealedBytes)
    {
        if (sealedBytes.Length < NonceBytes + TagBytes)
        {
            return null;
        }

        var plain = new byte[sealedBytes.Length - NonceBytes - TagBytes];
        try
        {
            _aes.Decrypt(sealedBytes[..NonceBytes], sealedBytes[(NonceBytes + TagBytes)..], sealedBytes.Slice(NonceBytes, TagBytes), plain);
            return plain;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
    }

    public byte[] Digest(ReadOnlySpan<byte> plain) => HMACSHA256.HashData(_digestKey, plain);

    public void Dispose()
    {
        _aes.Dispose();
        CryptographicOperations.ZeroMemory(_digestKey);
    }
}
