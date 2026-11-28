namespace SmkDoc.Application.Modules.Authoring.Templates.Commands.UpdateTemplateDetails;

public sealed record UpdateTemplateDetailsCommand(
    Guid TemplateId,
    string Name,
    string? Category,
    long ExpectedVersion = 1,
    bool? IsActive = null
);
