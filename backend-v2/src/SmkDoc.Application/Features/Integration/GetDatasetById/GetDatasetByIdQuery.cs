using MediatR;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.GetDatasetById;

public sealed record GetDatasetByIdQuery(Guid DatasetId) : IRequest<DatasetDto>;

public sealed class GetDatasetByIdQueryHandler(IIntegrationReadModel readModel)
    : IRequestHandler<GetDatasetByIdQuery, DatasetDto>
{
    public async Task<DatasetDto> Handle(GetDatasetByIdQuery request, CancellationToken cancellationToken) =>
        await readModel.GetDatasetByIdAsync(request.DatasetId, cancellationToken)
        ?? throw NotFoundException.For<Dataset>(request.DatasetId);
}
