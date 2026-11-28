using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace DisplayPilot.Remote.Tests;

[TestClass]
public class CertificateTests
{
    private static string TempDir() => Path.Combine(Path.GetTempPath(), "dp-cert-" + Guid.NewGuid().ToString("N"));

    private static X509Chain ChainFor(X509Certificate2 ca)
    {
        var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(ca);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
        return chain;
    }

    [TestMethod]
    public void ServerCertificateChainsToThePublicLocalCaOnly()
    {
        string dir = TempDir();
        try
        {
            using var set = RemoteCertificate.LoadOrCreate(dir);
            using var ca = X509CertificateLoader.LoadCertificate(set.CaPublicDer);
            Assert.IsFalse(ca.HasPrivateKey, "Telefona verilecek kök sertifika özel anahtar içermemeli.");
            Assert.IsTrue(ca.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
            Assert.IsTrue(set.Server.HasPrivateKey);
            Assert.AreNotEqual(set.Server.Subject, set.Server.Issuer, "Sunucu sertifikası kendinden imzalı olmamalı.");
            var chain = ChainFor(ca);
            Assert.IsTrue(chain.Build(set.Server), string.Join("; ", chain.ChainStatus.Select(s => s.StatusInformation)));
        }
        finally { try { Directory.Delete(dir, true); } catch { /* geçici */ } }
    }

    [TestMethod]
    public void CertificatesArePersistedAndReused()
    {
        string dir = TempDir();
        try
        {
            string first, second;
            byte[] caFirst, caSecond;
            using (var a = RemoteCertificate.LoadOrCreate(dir)) { first = a.Server.Thumbprint; caFirst = a.CaPublicDer; }
            using (var b = RemoteCertificate.LoadOrCreate(dir)) { second = b.Server.Thumbprint; caSecond = b.CaPublicDer; }
            Assert.AreEqual(first, second);
            CollectionAssert.AreEqual(caFirst, caSecond, "Telefona kurulan kök sertifika sabit kalmalı.");
        }
        finally { try { Directory.Delete(dir, true); } catch { /* geçici */ } }
    }

    [TestMethod]
    public void NameConstraintsKeepTheCaFromSigningPublicAddresses()
    {
        string dir = TempDir();
        try
        {
            using var set = RemoteCertificate.LoadOrCreate(dir);
            using var caWithKey = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(dir, "remote-ca.pfx"), null, X509KeyStorageFlags.UserKeySet);
            using var caPublic = X509CertificateLoader.LoadCertificate(set.CaPublicDer);

            X509Certificate2 Issue(IPAddress ip)
            {
                using var rsa = RSA.Create(2048);
                var req = new CertificateRequest("CN=test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                var san = new SubjectAlternativeNameBuilder(); san.AddIpAddress(ip); req.CertificateExtensions.Add(san.Build());
                req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
                using var signed = req.Create(caWithKey, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30), RandomNumberGenerator.GetBytes(8));
                return X509CertificateLoader.LoadCertificate(signed.RawData);
            }

            using var privateLeaf = Issue(IPAddress.Parse("192.168.5.20"));
            var okChain = ChainFor(caPublic);
            Assert.IsTrue(okChain.Build(privateLeaf), string.Join("; ", okChain.ChainStatus.Select(s => s.StatusInformation)));

            using var publicLeaf = Issue(IPAddress.Parse("8.8.8.8"));
            var badChain = ChainFor(caPublic);
            Assert.IsFalse(badChain.Build(publicLeaf), "Kök sertifika genel internet adresi için geçerli sertifika imzalayamamalı.");
            Assert.IsTrue(badChain.ChainStatus.Any(s => s.Status.HasFlag(X509ChainStatusFlags.HasNotPermittedNameConstraint)));
        }
        finally { try { Directory.Delete(dir, true); } catch { /* geçici */ } }
    }
}