namespace SmkDoc.Application.Common.Interfaces;

public interface IApiKeyCrypto
{
    GeneratedApiKey Generate();

    bool TryParseHeaderKey(string rawKey, out string keyPrefix, out string secret);

    string ComputeHmac(string secret);

    bool VerifySecret(string secret, string expectedHmacHex);
}
