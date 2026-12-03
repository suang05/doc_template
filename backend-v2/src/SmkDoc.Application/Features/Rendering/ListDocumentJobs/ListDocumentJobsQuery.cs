using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.ListDocumentJobs;

public sealed record ListDocumentJobsQuery(string? Cursor, int Limit, string? Status)
    : IRequest<CursorPagedResult<DocumentJobSummaryDto>>;
