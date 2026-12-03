using System.Collections.Frozen;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Infrastructure.ExternalData;

public sealed class SqlDriverStrategyRegistry(IEnumerable<ISqlDriverStrategy> strategies)
{
    private readonly FrozenDictionary<DatabaseProvider, ISqlDriverStrategy> _strategies =
        strategies.ToFrozenDictionary(s => s.Provider);

    public ISqlDriverStrategy GetRequired(DatabaseProvider provider) =>
        _strategies.TryGetValue(provider, out var strategy)
            ? strategy
            : throw new DomainValidationException($"Unsupported database provider '{provider}'.", ErrorCodes.UnsupportedFormat);
}
