using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.GetTemplateById;

public sealed record GetTemplateByIdQuery(Guid TemplateId) : IRequest<TemplateDto>;

public sealed class GetTemplateByIdQueryHandler(ITemplateReadModel readModel)
    : IRequestHandler<GetTemplateByIdQuery, TemplateDto>
{
    public async Task<TemplateDto> Handle(GetTemplateByIdQuery request, CancellationToken cancellationToken) =>
        await readModel.GetByIdAsync(request.TemplateId, cancellationToken)
        ?? throw NotFoundException.For<Template>(request.TemplateId);
}
