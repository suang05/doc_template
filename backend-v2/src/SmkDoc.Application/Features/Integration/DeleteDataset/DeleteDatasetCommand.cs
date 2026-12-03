using MediatR;

namespace SmkDoc.Application.Features.Integration.DeleteDataset;

public sealed record DeleteDatasetCommand(Guid DatasetId) : IRequest<Unit>;
