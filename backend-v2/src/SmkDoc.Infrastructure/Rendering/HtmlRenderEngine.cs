using System.Text;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Infrastructure.Rendering;

public sealed class HtmlRenderEngine : IRenderEngine
{
    public string SupportedFormat => "Html";

    public async Task RenderAsync(RenderEngineInput input, Stream destination, CancellationToken ct)
    {
        if (input.TemplateStream.CanSeek)
        {
            input.TemplateStream.Position = 0;
        }

        string templateText;
        using (var reader = new StreamReader(input.TemplateStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 65_536, leaveOpen: true))
        {
            templateText = await reader.ReadToEndAsync(ct);
        }

        var context = ScribanSandboxRunner.CreateContext(input.BoundData, input.EffectiveProfile);
        var rendered = ScribanSandboxRunner.RenderText(templateText, context, input.BoundData.StrictVariables);
        var finalHtml = ThaiTextNormalizer.EnsureThaiTypographyAndFonts(rendered, input.EffectiveProfile, input.TenantFonts);

        await using var writer = new StreamWriter(destination, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 65_536, leaveOpen: true);
        await writer.WriteAsync(finalHtml.AsMemory(), ct);
        await writer.FlushAsync(ct);
    }
}
