using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PhonePad;

public static class Certificates
{
    public static byte[] CreatePfx()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=PhonePad", key, HashAlgorithmName.SHA256);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(20));
        return cert.Export(X509ContentType.Pfx);
    }

    public static X509Certificate2 Load(byte[] pfx) => X509CertificateLoader.LoadPkcs12(pfx, null);

    public static byte[] Fingerprint(X509Certificate2 cert) => SHA256.HashData(cert.RawData);
}
