using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Authoring;

public sealed class Font : AggregateRoot<FontId>, IMustHaveTenant
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.Ordinal)
    {
        "ttf",
        "otf",
        "woff2",
    };

    private static readonly HashSet<string> AllowedStyles = new(StringComparer.Ordinal)
    {
        "normal",
        "italic",
    };

    private Font()
    {
    }

    public TenantId TenantId { get; private init; }

    public FontSlug Slug { get; private init; } = null!;

    public string FileExt { get; private init; } = string.Empty;

    public string FamilyName { get; private init; } = string.Empty;

    public int Weight { get; private init; }

    public string Style { get; private init; } = string.Empty;

    public string StorageKey { get; private init; } = string.Empty;

    public Sha256Hash Sha256Hex { get; private init; } = null!;

    public static Font Create(FontCreationInput input, DateTimeOffset now) =>
        CreateWithId(FontId.New(), input, now);

    public static Font CreateWithId(FontId id, FontCreationInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        Guard.NotEmpty(id.Value);

        var ext = Guard.NotNullOrWhiteSpace(input.FileExt, 10).TrimStart('.').ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
        {
            throw DomainValidationException.InvalidFormat(nameof(FileExt), ext);
        }

        var style = Guard.NotNullOrWhiteSpace(input.Style, 20).ToLowerInvariant();
        if (!AllowedStyles.Contains(style))
        {
            throw DomainValidationException.InvalidFormat(nameof(Style), style);
        }

        var weight = Guard.InRange(input.Weight, 100, 900);
        if (weight % 100 != 0)
        {
            throw DomainValidationException.InvalidFormat(nameof(Weight), "Font weight must be a multiple of 100 (100..900).");
        }

        var font = new Font
        {
            Id = id,
            TenantId = input.TenantId,
            Slug = input.Slug,
            FileExt = ext,
            FamilyName = Guard.NotNullOrWhiteSpace(input.FamilyName, 120),
            Weight = weight,
            Style = style,
            StorageKey = Guard.NotNullOrWhiteSpace(input.StorageKey, 500),
            Sha256Hex = input.Sha256,
        };
        font.InitializeRoot(now);
        return font;
    }
}
