using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.ListGenerationLogs;

public sealed record ListGenerationLogsQuery(string? Cursor, int Limit, string? TemplateSlug, string? Status)
    : IRequest<CursorPagedResult<GenerationLogSummaryDto>>;
