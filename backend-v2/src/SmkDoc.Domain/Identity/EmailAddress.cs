using System.Text.RegularExpressions;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Identity;

public sealed partial record EmailAddress
{
    private EmailAddress(string value) => Value = value;

    public string Value { get; }

    public static EmailAddress Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw DomainValidationException.Required(nameof(EmailAddress));
        }

        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Length > 254 || !EmailRegex().IsMatch(normalized))
        {
            throw DomainValidationException.InvalidFormat(nameof(EmailAddress), normalized);
        }

        return new EmailAddress(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled, matchTimeoutMilliseconds: 100)]
    private static partial Regex EmailRegex();
}
