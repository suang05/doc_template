using System.Collections.Frozen;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Infrastructure.Rendering;

public sealed class RenderEngineFactory(IEnumerable<IRenderEngine> engines) : IRenderEngineFactory
{
    private readonly FrozenDictionary<string, IRenderEngine> _engines =
        engines.ToFrozenDictionary(e => e.SupportedFormat, StringComparer.OrdinalIgnoreCase);

    public IRenderEngine GetEngine(string templateFormat) =>
        _engines.TryGetValue(templateFormat, out var engine)
            ? engine
            : throw new DomainValidationException($"Unsupported template format '{templateFormat}'.", ErrorCodes.UnsupportedFormat);
}
