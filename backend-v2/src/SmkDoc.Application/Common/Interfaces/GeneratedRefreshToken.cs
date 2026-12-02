namespace SmkDoc.Application.Common.Interfaces;

public sealed record GeneratedRefreshToken(string RawToken, string TokenHashHex, DateTimeOffset ExpiresAt);
