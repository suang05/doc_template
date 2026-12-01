namespace SmkDoc.Domain.Common;

public interface IMustHaveTenant
{
    TenantId TenantId { get; }
}
