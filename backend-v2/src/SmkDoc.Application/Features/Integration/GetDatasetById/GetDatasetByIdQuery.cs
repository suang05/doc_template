using MediatR;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.GetDatasetById;

public sealed record GetDatasetByIdQuery(Guid DatasetId) : IRequest<DatasetDto>;
