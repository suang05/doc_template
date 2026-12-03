using System.Security.Cryptography;
using System.Text;

namespace SmkDoc.Application.Common.Models;

public static class PayloadFingerprintHasher
{
    public static string Compute(string operationKey, ReadOnlySpan<byte> canonicalPayloadUtf8)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hasher.AppendData(Encoding.UTF8.GetBytes(operationKey));
        hasher.AppendData([0x1F]);
        hasher.AppendData(canonicalPayloadUtf8);
        return Convert.ToHexStringLower(hasher.GetHashAndReset());
    }
}
