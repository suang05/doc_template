using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed record ValidateTemplatePayloadRequest
{
    public int? VersionNumber { get; init; }

    [Required]
    public required JsonElement Payload { get; init; }
}
