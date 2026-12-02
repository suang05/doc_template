using System.Text.RegularExpressions;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Tenancy;

public sealed partial record TenantSlug
{
    private TenantSlug(string value) => Value = value;

    public string Value { get; }

    public static TenantSlug Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw DomainValidationException.Required(nameof(TenantSlug));
        }

        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Length > 100 || !SlugRegex().IsMatch(normalized))
        {
            throw DomainValidationException.InvalidFormat(nameof(TenantSlug), normalized);
        }

        return new TenantSlug(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.Compiled, matchTimeoutMilliseconds: 100)]
    private static partial Regex SlugRegex();
}
