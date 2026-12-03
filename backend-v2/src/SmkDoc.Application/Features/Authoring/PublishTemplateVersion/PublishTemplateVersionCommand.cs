using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.PublishTemplateVersion;

public sealed record PublishTemplateVersionCommand(
    Guid TemplateId,
    int VersionNumber,
    long ExpectedVersion) : IRequest<TemplateDto>;
