using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.CancelDocumentJob;

public sealed class CancelDocumentJobCommandHandler(
    IDocumentJobRepository jobRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CancelDocumentJobCommand, DocumentJobStatusDto>
{
    public async Task<DocumentJobStatusDto> Handle(CancelDocumentJobCommand request, CancellationToken cancellationToken)
    {
        var job = await jobRepository.FindByIdWithItemsAsync((DocumentJobId)request.JobId, cancellationToken)
            ?? throw NotFoundException.For<DocumentJob>(request.JobId);

        job.RequestCancel(timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
        return job.ToStatusDto();
    }
}
