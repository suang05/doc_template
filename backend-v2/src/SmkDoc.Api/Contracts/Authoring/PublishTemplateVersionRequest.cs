using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed record PublishTemplateVersionRequest
{
    [Range(1, int.MaxValue)]
    public required int VersionNumber { get; init; }
}
