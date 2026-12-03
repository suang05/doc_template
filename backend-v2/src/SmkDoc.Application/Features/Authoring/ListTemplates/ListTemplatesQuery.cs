using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.ListTemplates;

public sealed record ListTemplatesQuery(
    int Page,
    int PageSize,
    string? Search,
    string? Category,
    string? Sort) : IRequest<PagedResult<TemplateSummaryDto>>;
