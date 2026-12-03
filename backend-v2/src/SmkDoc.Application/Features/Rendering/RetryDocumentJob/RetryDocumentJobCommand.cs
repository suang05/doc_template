using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.RetryDocumentJob;

public sealed record RetryDocumentJobCommand(Guid JobId) : IRequest<DocumentJobStatusDto>;
