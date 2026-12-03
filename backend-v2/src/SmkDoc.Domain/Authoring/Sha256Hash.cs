using System.Text.RegularExpressions;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Authoring;

public sealed partial record Sha256Hash
{
    private Sha256Hash(string value) => Value = value;

    public string Value { get; }

    public static Sha256Hash Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw DomainValidationException.Required(nameof(Sha256Hash));
        }

        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Length != 64 || !HexRegex().IsMatch(normalized))
        {
            throw DomainValidationException.InvalidFormat(nameof(Sha256Hash), normalized);
        }

        return new Sha256Hash(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^[0-9a-f]{64}$", RegexOptions.Compiled, matchTimeoutMilliseconds: 100)]
    private static partial Regex HexRegex();
}
