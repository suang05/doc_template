using System.Text.RegularExpressions;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Authoring;

public sealed partial record FontSlug
{
    private FontSlug(string value) => Value = value;

    public string Value { get; }

    public static FontSlug Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw DomainValidationException.Required(nameof(FontSlug));
        }

        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Length > 120 || !SlugRegex().IsMatch(normalized))
        {
            throw DomainValidationException.InvalidFormat(nameof(FontSlug), normalized);
        }

        return new FontSlug(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.Compiled, matchTimeoutMilliseconds: 100)]
    private static partial Regex SlugRegex();
}
