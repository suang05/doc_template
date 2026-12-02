using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.ListApiKeys;

public sealed record ListApiKeysQuery(int Page, int PageSize) : IRequest<PagedResult<ApiKeySummaryDto>>;
