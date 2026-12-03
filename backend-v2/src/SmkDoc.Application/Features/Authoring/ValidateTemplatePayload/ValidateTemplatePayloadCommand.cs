using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.ValidateTemplatePayload;

public sealed record ValidateTemplatePayloadCommand(
    Guid TemplateId,
    int? VersionNumber,
    string PayloadJson) : IRequest<PayloadValidationResultDto>;
