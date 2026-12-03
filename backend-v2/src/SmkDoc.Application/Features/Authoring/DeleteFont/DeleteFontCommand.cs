using MediatR;

namespace SmkDoc.Application.Features.Authoring.DeleteFont;

public sealed record DeleteFontCommand(Guid FontId) : IRequest<Unit>;
