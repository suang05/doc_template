namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IRenderEngine
{
    string SupportedFormat { get; }

    Task RenderAsync(RenderEngineInput input, Stream destination, CancellationToken ct);
}
