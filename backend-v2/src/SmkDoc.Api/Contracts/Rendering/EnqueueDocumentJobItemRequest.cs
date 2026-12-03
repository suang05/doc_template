using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace SmkDoc.Api.Contracts.Rendering;

public sealed class EnqueueDocumentJobItemRequest
{
    [Required]
    public string DocumentRef { get; init; } = string.Empty;

    public JsonElement? Variables { get; init; }
}
