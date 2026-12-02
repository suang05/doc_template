using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class EncryptionOptions
{
    public const string SectionName = "Security:Encryption";

    [Required]
    public string ActiveKeyId { get; init; } = "v1";

    public Dictionary<string, string> KeyRing { get; } = new(StringComparer.Ordinal);
}
