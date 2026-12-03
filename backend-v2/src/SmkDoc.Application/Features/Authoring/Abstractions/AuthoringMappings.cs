using SmkDoc.Domain.Authoring;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public static class AuthoringMappings
{
    public static TemplateDto ToDto(this Template entity) =>
        new()
        {
            Id = entity.Id.Value,
            Slug = entity.Slug.Value,
            Name = entity.Name,
            Category = entity.Category,
            PublishedVersionNumber = entity.PublishedVersionNumber,
            IsActive = entity.IsActive,
            Versions = [.. entity.Versions
                .OrderByDescending(v => v.VersionNumber)
                .Select(ToDto)],
            Version = entity.Version,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
        };

    public static TemplateVersionDto ToDto(this TemplateVersion version) =>
        new()
        {
            Id = version.Id,
            VersionNumber = version.VersionNumber,
            Format = version.Format.ToString(),
            Status = version.Status.ToString(),
            Sha256Hex = version.Sha256Hex.Value,
            VariableSchema = version.VariableSchema,
            RenderProfile = ToDto(version.RenderProfile),
            DatasetBindings = [.. version.DatasetBindings
                .Select(b => new DatasetBindingDto
                {
                    Alias = b.Alias,
                    ParameterMap = b.ParameterMap,
                })],
            PublishedAt = version.PublishedAt,
            CreatedAt = version.CreatedAt,
        };

    public static RenderProfileDto ToDto(this RenderProfile profile) =>
        new()
        {
            PageSize = profile.PageSize,
            Orientation = profile.Orientation,
            MarginTopMm = profile.MarginTopMm,
            MarginRightMm = profile.MarginRightMm,
            MarginBottomMm = profile.MarginBottomMm,
            MarginLeftMm = profile.MarginLeftMm,
            CustomWidthMm = profile.CustomWidthMm,
            CustomHeightMm = profile.CustomHeightMm,
            HeaderHtml = profile.HeaderHtml,
            FooterHtml = profile.FooterHtml,
            DefaultLocale = profile.DefaultLocale,
            DefaultTimeZone = profile.DefaultTimeZone,
        };

    public static FontDto ToDto(this Font font) =>
        new()
        {
            Id = font.Id.Value,
            Slug = font.Slug.Value,
            FileExt = font.FileExt,
            FamilyName = font.FamilyName,
            Weight = font.Weight,
            Style = font.Style,
            Sha256Hex = font.Sha256Hex.Value,
            Version = font.Version,
            CreatedAt = font.CreatedAt,
            UpdatedAt = font.UpdatedAt,
        };

    public static StagedTemplateDto ToDto(this StagedTemplateRecord record) =>
        new()
        {
            StagedId = record.StagedId,
            FileName = record.FileName,
            Format = record.Format,
            FileSizeBytes = record.FileSizeBytes,
            Sha256Hex = record.Sha256Hex,
            DiscoveredVariables = record.DiscoveredVariables,
            SuggestedVariableSchema = record.SuggestedVariableSchema,
            ExpiresAt = record.ExpiresAt,
        };

    public static RenderProfile ToDomain(this RenderProfileDto dto) =>
        new()
        {
            PageSize = dto.PageSize,
            Orientation = dto.Orientation,
            MarginTopMm = dto.MarginTopMm,
            MarginRightMm = dto.MarginRightMm,
            MarginBottomMm = dto.MarginBottomMm,
            MarginLeftMm = dto.MarginLeftMm,
            CustomWidthMm = dto.CustomWidthMm,
            CustomHeightMm = dto.CustomHeightMm,
            HeaderHtml = dto.HeaderHtml,
            FooterHtml = dto.FooterHtml,
            DefaultLocale = dto.DefaultLocale,
            DefaultTimeZone = dto.DefaultTimeZone,
        };

    public static TemplatePublishAuditInput ToPublishAuditInput(this TemplateVersion version) =>
        new()
        {
            StorageKey = version.StorageKey,
            Format = version.Format,
            VariableSchemaJson = version.VariableSchema,
            DatasetBindings = [.. version.DatasetBindings
                .Select(b => new DatasetBindingDto { Alias = b.Alias, ParameterMap = b.ParameterMap })],
        };
}
