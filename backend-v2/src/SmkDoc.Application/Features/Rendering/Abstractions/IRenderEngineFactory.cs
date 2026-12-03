namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IRenderEngineFactory
{
    IRenderEngine GetEngine(string templateFormat);
}
