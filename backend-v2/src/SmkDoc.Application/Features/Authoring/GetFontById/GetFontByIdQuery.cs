using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.GetFontById;

public sealed record GetFontByIdQuery(Guid FontId) : IRequest<FontDto>;

public sealed class GetFontByIdQueryHandler(IFontReadModel readModel)
    : IRequestHandler<GetFontByIdQuery, FontDto>
{
    public async Task<FontDto> Handle(GetFontByIdQuery request, CancellationToken cancellationToken) =>
        await readModel.GetByIdAsync(request.FontId, cancellationToken)
        ?? throw NotFoundException.For<Font>(request.FontId);
}
