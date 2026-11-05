using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Islet.Platform.Phone;

/// <summary>
/// PHN-06: the per-install TLS certificate for phone sessions (ECDSA P-256, self-signed). Made once;
/// the PFX is kept DPAPI-protected for this Windows user, so the private key never sits on disk in
/// the clear. Its SHA-256 is the fingerprint the PC shows and LocalSend uses.
/// </summary>
public static class LocalCertificate
{
    /// <summary>The certificate with its private key; created and saved to <paramref name="file"/> the first time.</summary>
    public static X509Certificate2 LoadOrCreate(string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        if (File.Exists(file))
        {
            try
            {
                return Load(ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser));
            }
            catch (CryptographicException)
            {
                // Another user's or a damaged file: make a new one (the fingerprint changes; the PC shows the new one).
            }
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN=Islet {Environment.MachineName}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, 0, critical: true));
        var now = DateTimeOffset.UtcNow;
        using var created = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(5));
        var pfx = created.Export(X509ContentType.Pkcs12);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, ProtectedData.Protect(pfx, null, DataProtectionScope.CurrentUser));
        return Load(pfx);
    }

    /// <summary>Lowercase hex SHA-256 of the certificate (LocalSend's fingerprint).</summary>
    public static string Fingerprint(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));
    }

    // Loaded from PKCS#12 so Windows' TLS (SChannel) can use the key; ephemeral keys don't work there.
    private static X509Certificate2 Load(byte[] pfx) =>
        X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.UserKeySet);
}
