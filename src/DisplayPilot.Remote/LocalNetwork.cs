using System.Formats.Asn1;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace DisplayPilot.Remote;

/// <summary>Yerel ağ adresleri ve "yalnızca yerel ağ" denetimi.</summary>
public static class LocalNetwork
{
    /// <summary>Özel (RFC 1918 / bağlantı-yerel / ULA) veya döngü adresi mi? Genel internet adresleri reddedilir.</summary>
    public static bool IsPrivateOrLoopback(IPAddress? address)
    {
        if (address is null) return false;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 10 ||
                   (b[0] == 172 && b[1] is >= 16 and <= 31) ||
                   (b[0] == 192 && b[1] == 168) ||
                   (b[0] == 169 && b[1] == 254);
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            return address.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC; // fe80::/10, fc00::/7
        }
        return false;
    }

    /// <summary>Bu bilgisayarın çalışan arayüzlerindeki özel IPv4 adresleri (telefonun bağlanacağı adresler).</summary>
    public static IReadOnlyList<IPAddress> PrivateIPv4Addresses()
    {
        var list = new List<IPAddress>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivateOrLoopback(ua.Address) &&
                        !ua.Address.ToString().StartsWith("169.254", StringComparison.Ordinal))
                        list.Add(ua.Address);
            }
        }
        catch (NetworkInformationException) { }
        return list;
    }
}

/// <summary>Sunucu sertifikası ve telefona kurulacak (yalnızca herkese açık kısmı olan) yerel kök sertifika.</summary>
public sealed class RemoteCertificateSet : IDisposable
{
    public RemoteCertificateSet(X509Certificate2 server, byte[] caPublicDer) { Server = server; CaPublicDer = caPublicDer; }
    public X509Certificate2 Server { get; }
    /// <summary>Yerel kök sertifikanın DER biçimi; özel anahtar içermez.</summary>
    public byte[] CaPublicDer { get; }
    public void Dispose() => Server.Dispose();
}

/// <summary>
/// Yerel ağ için HTTPS sertifikaları. Bilgisayara özel, yalnızca özel ağ adreslerine (127/8, 10/8, 172.16/12, 192.168/16) ve
/// bu bilgisayarın adına izin veren (Name Constraints) bir yerel kök sertifika üretilir; sunucu sertifikası onunla imzalanır.
/// Telefona yalnızca kök sertifikanın herkese açık kısmı kurulur; IP adresi değişince sunucu sertifikası kendiliğinden yenilenir.
/// </summary>
public static class RemoteCertificate
{
    private const X509KeyStorageFlags Flags = X509KeyStorageFlags.UserKeySet;

    public static RemoteCertificateSet LoadOrCreate(string directory)
    {
        Directory.CreateDirectory(directory);
        string caPath = Path.Combine(directory, "remote-ca.pfx");
        string serverPath = Path.Combine(directory, "remote-cert.pfx");
        using var ca = LoadCa(caPath) ?? CreateCa(caPath);
        var server = LoadServer(serverPath, ca) ?? CreateServer(serverPath, ca);
        return new RemoteCertificateSet(server, ca.Export(X509ContentType.Cert));
    }

    private static X509Certificate2? TryLoad(string path)
    {
        try { return File.Exists(path) ? X509CertificateLoader.LoadPkcs12FromFile(path, null, Flags) : null; }
        catch (Exception ex) when (ex is CryptographicException or IOException) { return null; }
    }

    private static X509Certificate2? LoadCa(string path)
    {
        var cert = TryLoad(path);
        if (cert is null) return null;
        bool ok = cert.HasPrivateKey && cert.NotBefore < DateTime.UtcNow && cert.NotAfter > DateTime.UtcNow.AddDays(90) &&
                  cert.Extensions.OfType<X509BasicConstraintsExtension>().Any(x => x.CertificateAuthority);
        if (ok) return cert;
        cert.Dispose();
        return null;
    }

    private static X509Certificate2? LoadServer(string path, X509Certificate2 ca)
    {
        var cert = TryLoad(path);
        if (cert is null) return null;
        bool ok = cert.HasPrivateKey && cert.NotBefore < DateTime.UtcNow && cert.NotAfter > DateTime.UtcNow.AddDays(30) &&
                  cert.IssuerName.RawData.AsSpan().SequenceEqual(ca.SubjectName.RawData) &&
                  CoversCurrentAddresses(cert);
        if (ok) return cert;
        cert.Dispose();
        return null;
    }

    /// <summary>Sertifikadaki IP adresleri, bu bilgisayarın şu anki özel IPv4 adreslerini kapsıyor mu?</summary>
    private static bool CoversCurrentAddresses(X509Certificate2 cert)
    {
        try
        {
            var ext = cert.Extensions.FirstOrDefault(x => x.Oid?.Value == "2.5.29.17");
            if (ext is null) return false;
            var covered = new X509SubjectAlternativeNameExtension(ext.RawData, ext.Critical).EnumerateIPAddresses().ToHashSet();
            return LocalNetwork.PrivateIPv4Addresses().All(covered.Contains);
        }
        catch (Exception ex) when (ex is CryptographicException or AsnContentException) { return false; }
    }

    private static string? SafeMachineName()
    {
        string name = Environment.MachineName;
        return System.Text.RegularExpressions.Regex.IsMatch(name, "^[A-Za-z0-9-]{1,63}$") ? name.ToLowerInvariant() : null;
    }

    private static X509Certificate2 CreateCa(string path)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN=DisplayPilot Local CA ({Environment.MachineName})", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(BuildNameConstraints(SafeMachineName()));
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        byte[] pfx = created.Export(X509ContentType.Pfx);
        File.WriteAllBytes(path, pfx);
        return X509CertificateLoader.LoadPkcs12(pfx, null, Flags);
    }

    private static X509Certificate2 CreateServer(string path, X509Certificate2 ca)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=DisplayPilot", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, true, false));
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        if (SafeMachineName() is { } machine) san.AddDnsName(machine);
        san.AddIpAddress(IPAddress.Loopback);
        foreach (var ip in LocalNetwork.PrivateIPv4Addresses()) san.AddIpAddress(ip);
        request.CertificateExtensions.Add(san.Build());
        byte[] serial = RandomNumberGenerator.GetBytes(16);
        serial[0] &= 0x7F; // pozitif sayı
        using var signed = request.Create(ca, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(365), serial);
        using var withKey = signed.CopyWithPrivateKey(rsa);
        byte[] pfx = withKey.Export(X509ContentType.Pfx);
        File.WriteAllBytes(path, pfx);
        // Windows (SChannel) anahtarın kalıcı olmasını ister; dışa aktarıp yeniden yüklemek bunu sağlar.
        return X509CertificateLoader.LoadPkcs12(pfx, null, Flags);
    }

    /// <summary>RFC 5280 Name Constraints: kök sertifika yalnızca özel ağ adresleri ve bu bilgisayarın adı için sertifika imzalayabilir.</summary>
    internal static X509Extension BuildNameConstraints(string? machineName)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true))) // permittedSubtrees
        {
            void Dns(string name)
            {
                using (writer.PushSequence())
                    writer.WriteCharacterString(UniversalTagNumber.IA5String, name, new Asn1Tag(TagClass.ContextSpecific, 2));
            }
            void Net(byte a, byte b, byte maskA, byte maskB)
            {
                using (writer.PushSequence())
                    writer.WriteOctetString([a, b, 0, 0, maskA, maskB, 0, 0], new Asn1Tag(TagClass.ContextSpecific, 7));
            }
            Dns("localhost");
            if (machineName is not null) Dns(machineName);
            using (writer.PushSequence()) writer.WriteOctetString([127, 0, 0, 0, 255, 0, 0, 0], new Asn1Tag(TagClass.ContextSpecific, 7));
            using (writer.PushSequence()) writer.WriteOctetString([10, 0, 0, 0, 255, 0, 0, 0], new Asn1Tag(TagClass.ContextSpecific, 7));
            using (writer.PushSequence()) writer.WriteOctetString([172, 16, 0, 0, 255, 240, 0, 0], new Asn1Tag(TagClass.ContextSpecific, 7));
            Net(192, 168, 255, 255);
        }
        return new X509Extension(new Oid("2.5.29.30"), writer.Encode(), true);
    }
}