using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.GetFontById;

public sealed record GetFontByIdQuery(Guid FontId) : IRequest<FontDto>;
