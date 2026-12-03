using System.Text.RegularExpressions;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Integration;

public sealed partial record DatasetAlias
{
    private DatasetAlias(string value) => Value = value;

    public string Value { get; }

    public static DatasetAlias Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw DomainValidationException.Required(nameof(DatasetAlias));
        }

        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Length > 64 || !AliasRegex().IsMatch(normalized))
        {
            throw DomainValidationException.InvalidFormat(nameof(DatasetAlias), normalized);
        }

        return new DatasetAlias(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,63}$", RegexOptions.Compiled, matchTimeoutMilliseconds: 100)]
    private static partial Regex AliasRegex();
}
