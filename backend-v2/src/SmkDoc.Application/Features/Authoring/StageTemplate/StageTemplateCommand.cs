using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.StageTemplate;

public sealed record StageTemplateCommand(string FileName, Stream FileContent) : IRequest<StagedTemplateDto>;

public sealed class StageTemplateCommandValidator : AbstractValidator<StageTemplateCommand>
{
    public StageTemplateCommandValidator()
    {
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.FileContent).NotNull();
    }
}

public sealed class StageTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateAssetIngestor assetIngestor,
    IStoragePort storagePort,
    IStagedTemplateStore stagedStore) : IRequestHandler<StageTemplateCommand, StagedTemplateDto>
{
    private static readonly TimeSpan StagedTtl = TimeSpan.FromMinutes(30);

    public async Task<StagedTemplateDto> Handle(StageTemplateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        await using var ingested = await assetIngestor.InspectAndSpoolAsync(
            request.FileContent,
            request.FileName,
            expectedFormat: null,
            cancellationToken);

        var stagedId = Guid.CreateVersion7();
        var tempKey = StorageObjectKeys.StagedTemplateSource(tenantId.Value, stagedId, ingested.FileExtension);
        await storagePort.UploadAsync(tempKey, ingested.SpoolStream, ingested.ContentType, cancellationToken);

        var record = new StagedTemplateRecord
        {
            StagedId = stagedId,
            TenantId = tenantId.Value,
            FileName = request.FileName.Trim(),
            Format = ingested.Format.ToString(),
            FileExtension = ingested.FileExtension,
            ContentType = ingested.ContentType,
            TempStorageKey = tempKey,
            FileSizeBytes = ingested.FileSizeBytes,
            Sha256Hex = ingested.Sha256Hex,
            DiscoveredVariables = ingested.DiscoveredVariables,
            SuggestedVariableSchema = ingested.SuggestedVariableSchemaJson,
            CreatedAt = ingested.IngestedAt,
            ExpiresAt = ingested.IngestedAt.Add(StagedTtl),
        };

        try
        {
            await stagedStore.SaveAsync(record, cancellationToken);
            return record.ToDto();
        }
        catch
        {
            await DeleteBestEffortAsync(tempKey);
            throw;
        }
    }

    private async Task DeleteBestEffortAsync(string key)
    {
        try
        {
            await storagePort.DeleteAsync(key, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // Never mask Redis Fail-Fast 503 exception.
        }
        catch (IOException)
        {
            // Never mask Redis Fail-Fast 503 exception.
        }
        catch (ExternalServiceException)
        {
            // Never mask Redis Fail-Fast 503 exception.
        }
    }
}
