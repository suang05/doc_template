using MediatR;

namespace SmkDoc.Application.Features.Rendering.ProcessClaimedDocumentJob;

public sealed record ProcessClaimedDocumentJobCommand(Guid JobId, string WorkerId, TimeSpan LeaseDuration) : IRequest;
