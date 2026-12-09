namespace SmkDoc.Application.Common.Interfaces;

public interface IApiKeyCrypto
{
    GeneratedApiKey Generate();

    bool TryParseHeaderKey(string rawKey, out string keyPrefix, out string secret);

    bool VerifySecret(string secret, string expectedHmacHex);
}
