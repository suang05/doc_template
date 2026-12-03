using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.RollbackTemplateVersion;

public sealed record RollbackTemplateVersionCommand(
    Guid TemplateId,
    int TargetVersionNumber,
    long ExpectedVersion) : IRequest<TemplateDto>;
