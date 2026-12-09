namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed record TemplateVersionSourceTarget(
    string TemplateSlug,
    int VersionNumber,
    string Format,
    string StorageKey,
    string Sha256Hex);
