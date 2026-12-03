using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.CancelDocumentJob;

public sealed record CancelDocumentJobCommand(Guid JobId) : IRequest<DocumentJobStatusDto>;
