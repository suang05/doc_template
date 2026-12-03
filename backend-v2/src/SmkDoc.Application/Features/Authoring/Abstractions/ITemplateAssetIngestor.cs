using SmkDoc.Domain.Authoring;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed class IngestedTemplateAsset : IAsyncDisposable
{
    public required Stream SpoolStream { get; init; }

    public required TemplateFormat Format { get; init; }

    public required string FileExtension { get; init; }

    public required string ContentType { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }

    public required IReadOnlyList<string> DiscoveredVariables { get; init; }

    public required string SuggestedVariableSchemaJson { get; init; }

    public required DateTimeOffset IngestedAt { get; init; }

    public ValueTask DisposeAsync() => SpoolStream.DisposeAsync();
}

public interface ITemplateAssetIngestor
{
    Task<IngestedTemplateAsset> InspectAndSpoolAsync(
        Stream source,
        string fileName,
        TemplateFormat? expectedFormat,
        CancellationToken ct);

    Task AuditStoredTemplateAsync(
        string storageKey,
        TemplateFormat format,
        string variableSchemaJson,
        IReadOnlyList<DatasetBindingDto> datasetBindings,
        CancellationToken ct);

    Task<PayloadValidationResultDto> ValidatePayloadAsync(
        string variableSchemaJson,
        string payloadJson,
        CancellationToken ct);
}
