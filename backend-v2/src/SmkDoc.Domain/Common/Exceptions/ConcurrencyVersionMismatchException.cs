using System.Globalization;

namespace SmkDoc.Domain.Common.Exceptions;

public sealed class ConcurrencyVersionMismatchException(long actualVersion, long expectedVersion)
    : DomainException(
        string.Create(
            CultureInfo.InvariantCulture,
            $"Version mismatch: expected v{expectedVersion}, but current resource version is v{actualVersion}. Reload and retry."),
        ErrorCodes.PreconditionFailed)
{
    public long ActualVersion { get; } = actualVersion;

    public long ExpectedVersion { get; } = expectedVersion;
}
