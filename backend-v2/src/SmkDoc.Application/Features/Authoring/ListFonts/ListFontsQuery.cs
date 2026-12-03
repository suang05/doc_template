using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.ListFonts;

public sealed record ListFontsQuery(int Page, int PageSize, string? Search) : IRequest<PagedResult<FontDto>>;
