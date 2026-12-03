using FluentValidation;
using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.ValidateTemplatePayload;

public sealed record ValidateTemplatePayloadCommand(
    Guid TemplateId,
    int? VersionNumber,
    string PayloadJson) : IRequest<PayloadValidationResultDto>;

public sealed class ValidateTemplatePayloadCommandValidator : AbstractValidator<ValidateTemplatePayloadCommand>
{
    public ValidateTemplatePayloadCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.PayloadJson).NotEmpty();
    }
}

public sealed class ValidateTemplatePayloadCommandHandler(
    ITemplateReadModel readModel,
    ITemplateAssetIngestor assetIngestor) : IRequestHandler<ValidateTemplatePayloadCommand, PayloadValidationResultDto>
{
    public async Task<PayloadValidationResultDto> Handle(ValidateTemplatePayloadCommand request, CancellationToken cancellationToken)
    {
        var dto = await readModel.GetByIdAsync(request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        var targetVersionNumber = request.VersionNumber
            ?? dto.PublishedVersionNumber
            ?? (dto.Versions.Count > 0 ? dto.Versions[0].VersionNumber : (int?)null)
            ?? throw NotFoundException.For<TemplateVersion>(request.TemplateId);

        var version = dto.Versions.FirstOrDefault(v => v.VersionNumber == targetVersionNumber)
            ?? throw NotFoundException.For<TemplateVersion>(targetVersionNumber);

        return await assetIngestor.ValidatePayloadAsync(version.VariableSchema, request.PayloadJson, cancellationToken);
    }
}
