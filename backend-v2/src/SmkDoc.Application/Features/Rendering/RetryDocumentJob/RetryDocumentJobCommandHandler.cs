using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.RetryDocumentJob;

public sealed class RetryDocumentJobCommandHandler(
    IDocumentJobRepository jobRepository,
    IDocumentJobQueue jobQueue,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<RetryDocumentJobCommand, DocumentJobStatusDto>
{
    public async Task<DocumentJobStatusDto> Handle(RetryDocumentJobCommand request, CancellationToken cancellationToken)
    {
        var job = await jobRepository.FindByIdWithItemsAsync((DocumentJobId)request.JobId, cancellationToken)
            ?? throw NotFoundException.For<DocumentJob>(request.JobId);

        job.RequeueFailedItemsForRetry(timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
        await jobQueue.EnqueueAsync(job.Id.Value, job.TenantId.Value, cancellationToken);
        return job.ToStatusDto();
    }
}
