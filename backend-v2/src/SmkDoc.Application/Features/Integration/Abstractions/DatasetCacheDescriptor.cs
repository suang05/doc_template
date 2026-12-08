namespace SmkDoc.Application.Features.Integration.Abstractions;

public sealed record DatasetCacheDescriptor(Guid DatasetId, int CacheTtlSeconds);
