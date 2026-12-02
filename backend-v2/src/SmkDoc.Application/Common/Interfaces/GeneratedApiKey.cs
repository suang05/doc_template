namespace SmkDoc.Application.Common.Interfaces;

public sealed record GeneratedApiKey(string PlainTextKey, string KeyPrefix, string SecretHmacHash);
