using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.EnqueueDocumentJob;

public sealed class EnqueueDocumentJobCommandHandler(
    IRenderingPolicy policy,
    IDocumentJobRepository jobRepository,
    IDocumentJobQueue jobQueue,
    IUnitOfWork unitOfWork) : IRequestHandler<EnqueueDocumentJobCommand, DocumentJobStatusDto>
{
    public async Task<DocumentJobStatusDto> Handle(EnqueueDocumentJobCommand request, CancellationToken cancellationToken)
    {
        var outputFormat = RenderingMappings.ParseOutputFormat(request.OutputFormat);
        var manifest = await policy.ResolveActiveTemplateAsync(
            request.TemplateSlug, request.TemplateVersionNumber, cancellationToken);
        RenderingMappings.EnsureConversionSupported(manifest.Format, outputFormat);
        await policy.EnsureBatchQuotaAsync(request.Items.Count, cancellationToken);

        var specs = request.Items
            .Select((item, index) => new DocumentJobItemSpec
            {
                ItemIndex = index,
                DocumentRef = item.DocumentRef,
                VariablesJson = item.VariablesJson,
            })
            .ToList();

        var job = DocumentJob.Create(
            new DocumentJobCreationInput
            {
                TenantId = policy.CurrentTenantId,
                TemplateId = manifest.TemplateId,
                TemplateVersionNumber = manifest.VersionNumber,
                OutputFormat = outputFormat,
                BundleAsZip = request.BundleAsZip,
                Items = specs,
            },
            policy.UtcNow);

        jobRepository.Add(job);
        var dto = job.ToStatusDto();
        policy.SetIdempotencyResponse(dto);
        await unitOfWork.CommitAsync(cancellationToken);
        await jobQueue.EnqueueAsync(job.Id.Value, job.TenantId.Value, cancellationToken);
        return dto;
    }
}
