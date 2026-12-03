using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.GetGenerationLogPayload;

public sealed record GetGenerationLogPayloadQuery(Guid LogId) : IRequest<GenerationLogPayloadDto>;
