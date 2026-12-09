using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.PreviewDocument;

public sealed class PreviewDocumentCommandHandler(
    IRenderingPolicy policy,
    IDocumentSynthesizer synthesizer) : IRequestHandler<PreviewDocumentCommand, BinaryStreamDto>
{
    public async Task<BinaryStreamDto> Handle(PreviewDocumentCommand request, CancellationToken cancellationToken)
    {
        var outputFormat = RenderingMappings.ParseOutputFormat(request.OutputFormat);
        PublishedTemplateManifest? manifest = null;
        if (!string.IsNullOrWhiteSpace(request.TemplateSlug))
        {
            manifest = await policy.ResolveActiveTemplateAsync(
                request.TemplateSlug, request.TemplateVersionNumber, cancellationToken);
        }

        return await synthesizer.RenderPreviewStreamAsync(
            new PreviewRenderInput
            {
                TenantId = policy.CurrentTenantId.Value,
                Manifest = manifest,
                InlineTemplateContent = request.InlineTemplateContent,
                InlineTemplateFormat = request.InlineTemplateFormat,
                VariablesUtf8 = request.VariablesUtf8,
                DatasetParamsUtf8 = request.DatasetParamsUtf8,
                OutputFormat = outputFormat,
                RenderProfileOverride = request.RenderProfileOverride,
            },
            cancellationToken);
    }
}
