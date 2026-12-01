namespace SmkDoc.Domain.Common;

public interface IConcurrencyAware
{
    long Version { get; }
}
