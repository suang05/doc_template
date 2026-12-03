using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Api.Contracts.Rendering;

public sealed class GenerateDocumentRequest
{
    [Required]
    public string TemplateSlug { get; init; } = string.Empty;

    public int? TemplateVersionNumber { get; init; }

    [Required]
    public string DocumentRef { get; init; } = string.Empty;

    [Required]
    public string OutputFormat { get; init; } = "Pdf";

    public JsonElement? Variables { get; init; }

    public JsonElement? DatasetParams { get; init; }

    public bool? AllowRevision { get; init; }

    public RenderProfileOverrideDto? RenderProfileOverride { get; init; }
}
