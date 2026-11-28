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

/// <summary>Yerel ağ için kendinden imzalı HTTPS sertifikası (5 yıl); kullanıcı profilinde saklanır.</summary>
public static class RemoteCertificate
{
    public static X509Certificate2 LoadOrCreate(string pfxPath)
    {
        try
        {
            if (File.Exists(pfxPath))
            {
                var existing = X509CertificateLoader.LoadPkcs12FromFile(pfxPath, null, X509KeyStorageFlags.UserKeySet);
                if (existing.NotAfter > DateTime.UtcNow.AddDays(30) && existing.NotBefore < DateTime.UtcNow) return existing;
                existing.Dispose();
            }
        }
        catch (Exception ex) when (ex is CryptographicException or IOException) { /* yeniden oluşturulur */ }

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=DisplayPilot", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        try { san.AddDnsName(Environment.MachineName); } catch (ArgumentException) { }
        san.AddIpAddress(IPAddress.Loopback);
        foreach (var ip in LocalNetwork.PrivateIPv4Addresses()) san.AddIpAddress(ip);
        request.CertificateExtensions.Add(san.Build());
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
        byte[] pfx = created.Export(X509ContentType.Pfx);
        Directory.CreateDirectory(Path.GetDirectoryName(pfxPath)!);
        File.WriteAllBytes(pfxPath, pfx);
        // Windows (SChannel) anahtarın kalıcı olmasını ister; dışa aktarıp yeniden yüklemek bunu sağlar.
        return X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.UserKeySet);
    }
}