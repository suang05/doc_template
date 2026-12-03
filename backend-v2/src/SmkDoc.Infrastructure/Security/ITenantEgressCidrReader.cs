using System.Net;

namespace SmkDoc.Infrastructure.Security;

public interface ITenantEgressCidrReader
{
    Task<IReadOnlyList<IPNetwork>> GetAllowedCidrsAsync(Guid tenantId, CancellationToken ct);
}
