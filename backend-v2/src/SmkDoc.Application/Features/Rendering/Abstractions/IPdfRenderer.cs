namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IPdfRenderer
{
    Task<Stream> RenderHtmlToPdfAsync(HtmlPdfRenderRequest request, CancellationToken ct);

    Task<Stream> ConvertOfficeToPdfAsync(OfficePdfConvertRequest request, CancellationToken ct);
}
