using System.Text.RegularExpressions;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Authoring;

public sealed partial record DatasetBinding
{
    public string Alias { get; init; } = string.Empty;

    public Dictionary<string, string> ParameterMap { get; init; } = new(StringComparer.Ordinal);

    public static DatasetBinding Create(string alias, IReadOnlyDictionary<string, string>? parameterMap = null)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            throw DomainValidationException.Required(nameof(Alias));
        }

        var normalized = alias.Trim().ToLowerInvariant();
        if (normalized.Length > 64 || !AliasRegex().IsMatch(normalized))
        {
            throw DomainValidationException.InvalidFormat(nameof(Alias), normalized);
        }

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (parameterMap is not null)
        {
            foreach (var (key, value) in parameterMap)
            {
                if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(value))
                {
                    map[key.Trim()] = value.Trim();
                }
            }
        }

        return new DatasetBinding
        {
            Alias = normalized,
            ParameterMap = map,
        };
    }

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,63}$", RegexOptions.Compiled, matchTimeoutMilliseconds: 100)]
    private static partial Regex AliasRegex();
}
