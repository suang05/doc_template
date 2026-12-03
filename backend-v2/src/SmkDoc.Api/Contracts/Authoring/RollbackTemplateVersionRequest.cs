using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed record RollbackTemplateVersionRequest
{
    [Range(1, int.MaxValue)]
    public required int TargetVersionNumber { get; init; }
}
