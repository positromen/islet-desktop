using System.Net;
using Islet.Core.Phone;
using Islet.Platform.Phone;

namespace Islet.Platform.Tests.Phone;

public sealed class PhoneNetworkTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("islet-cert-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_certificate_is_made_once_kept_protected_and_keeps_its_fingerprint()
    {
        var file = Path.Combine(_folder, "phone.cert");
        string first;
        using (var made = LocalCertificate.LoadOrCreate(file))
        {
            made.HasPrivateKey.ShouldBeTrue();
            System.Security.Cryptography.X509Certificates.ECDsaCertificateExtensions.GetECDsaPublicKey(made).ShouldNotBeNull();
            first = LocalCertificate.Fingerprint(made);
        }

        first.Length.ShouldBe(64);
        first.ShouldBe(first.ToLowerInvariant());

        // The file on disk is DPAPI-sealed, not a readable PFX.
        var raw = File.ReadAllBytes(file);
        Should.Throw<System.Security.Cryptography.CryptographicException>(() => System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12(raw, null));

        using var again = LocalCertificate.LoadOrCreate(file);
        LocalCertificate.Fingerprint(again).ShouldBe(first);
        again.HasPrivateKey.ShouldBeTrue();
    }

    [Fact]
    public void A_damaged_certificate_file_is_replaced()
    {
        var file = Path.Combine(_folder, "phone.cert");
        File.WriteAllBytes(file, [1, 2, 3]);
        using var made = LocalCertificate.LoadOrCreate(file);
        made.HasPrivateKey.ShouldBeTrue();
    }

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("169.254.10.10", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("fe80::1", false)]
    public void Only_home_network_addresses_count_as_private(string address, bool expected) =>
        LanRules.IsPrivateLan(IPAddress.Parse(address)).ShouldBe(expected);

    [Fact]
    public void Peers_on_other_networks_may_not_connect()
    {
        LanRules.MayConnect(IPAddress.Parse("192.168.1.30")).ShouldBeTrue();
        LanRules.MayConnect(IPAddress.Loopback).ShouldBeTrue();
        LanRules.MayConnect(IPAddress.Parse("52.1.2.3")).ShouldBeFalse();
        LanRules.MayConnect(null).ShouldBeFalse();
        LanRules.Readable("0a1b2c3d4e5f60718293a4b5c6d7e8f9", 4).ShouldBe("0A:1B:2C:3D");
    }

    [Fact]
    public void This_pc_reports_a_lan_address_and_its_network_category()
    {
        // On a PC with no network this is null; then there's nothing more to check.
        var lan = LanAddress.Find();
        if (lan is null)
        {
            Assert.Skip("No private network on this PC right now.");
        }

        LanRules.IsPrivateLan(lan.Address).ShouldBeTrue();
        lan.Adapter.ShouldNotBeNullOrEmpty();
        TestContext.Current.SendDiagnosticMessage($"LAN adapter category private: {lan.PrivateCategory}");
    }
}
