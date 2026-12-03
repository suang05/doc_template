using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Api.Contracts.Rendering;

public sealed class PreviewDocumentRequest
{
    public string? TemplateSlug { get; init; }

    public int? TemplateVersionNumber { get; init; }

    public string? InlineTemplateContent { get; init; }

    public string? InlineTemplateFormat { get; init; }

    [Required]
    public string OutputFormat { get; init; } = "Pdf";

    public JsonElement? Variables { get; init; }

    public JsonElement? DatasetParams { get; init; }

    public RenderProfileOverrideDto? RenderProfileOverride { get; init; }
}
