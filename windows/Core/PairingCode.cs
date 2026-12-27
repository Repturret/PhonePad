using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PhonePad;

public static class PairingCode
{
    public static byte[] Commit(byte[] np) => SHA256.HashData(np);

    public static string Compute(byte[] certFp, byte[] np, byte[] nc)
    {
        var hash = SHA256.HashData([.. certFp, .. np, .. nc]);
        return (BinaryPrimitives.ReadUInt32BigEndian(hash) % 1_000_000).ToString("D6");
    }
}
