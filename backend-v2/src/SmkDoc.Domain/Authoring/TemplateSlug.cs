using System.Text.RegularExpressions;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Authoring;

public sealed partial record TemplateSlug
{
    private TemplateSlug(string value) => Value = value;

    public string Value { get; }

    public static TemplateSlug Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw DomainValidationException.Required(nameof(TemplateSlug));
        }

        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Length > 100 || !SlugRegex().IsMatch(normalized))
        {
            throw DomainValidationException.InvalidFormat(nameof(TemplateSlug), normalized);
        }

        return new TemplateSlug(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.Compiled, matchTimeoutMilliseconds: 100)]
    private static partial Regex SlugRegex();
}
