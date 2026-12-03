using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Api.Contracts.Rendering;

public sealed class EnqueueDocumentJobRequest
{
    [Required]
    public string TemplateSlug { get; init; } = string.Empty;

    public int? TemplateVersionNumber { get; init; }

    [Required]
    public string OutputFormat { get; init; } = "Pdf";

    public bool? BundleAsZip { get; init; } = true;

    [Required]
    public IReadOnlyList<EnqueueDocumentJobItemRequest> Items { get; init; } = [];
}
