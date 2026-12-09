using MediatR;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Authoring.DownloadTemplateVersionSource;

public sealed record DownloadTemplateVersionSourceQuery(Guid TemplateId, int VersionNumber)
    : IRequest<BinaryStreamDto>;
