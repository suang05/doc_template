using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class ResourceNotFoundException(string message) : AppException(message, ErrorCodes.NotFound)
{
    public static ResourceNotFoundException ForTenant(Guid tenantId) =>
        new($"Resource '{tenantId}' was not found.");
}
