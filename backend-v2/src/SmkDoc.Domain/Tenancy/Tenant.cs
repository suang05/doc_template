using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Tenancy.Events;

namespace SmkDoc.Domain.Tenancy;

public sealed class Tenant : AggregateRoot<TenantId>
{
    private List<string> _allowedEgressCidrs = [];

    private Tenant()
    {
    }

    public TenantSlug Slug { get; private set; } = null!;

    public string Name { get; private set; } = string.Empty;

    public TenantStatus Status { get; private set; }

    public TenantQuota Quota { get; private set; } = TenantQuota.Default();

    public WebhookConfig? WebhookConfig { get; private set; }

    public IReadOnlyList<string> AllowedEgressCidrs => _allowedEgressCidrs.AsReadOnly();

    public static Tenant Create(
        TenantSlug slug,
        string name,
        TenantQuota? quota,
        DateTimeOffset now)
    {
        var tenant = new Tenant
        {
            Id = TenantId.New(),
            Slug = slug,
            Name = Guard.NotNullOrWhiteSpace(name, 200),
            Status = TenantStatus.Active,
            Quota = quota is null ? TenantQuota.Default() : TenantQuota.Create(quota),
        };
        tenant.InitializeRoot(now);
        tenant.AddDomainEvent(new TenantCreatedDomainEvent(Guid.CreateVersion7(), tenant.Id, slug.Value, now));
        return tenant;
    }

    public void UpdateDetails(
        string name,
        WebhookConfig? webhookConfig,
        IReadOnlyList<string>? allowedEgressCidrs,
        DateTimeOffset now)
    {
        Name = Guard.NotNullOrWhiteSpace(name, 200);
        WebhookConfig = webhookConfig;
        if (allowedEgressCidrs is not null)
        {
            _allowedEgressCidrs = [.. allowedEgressCidrs
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => Guard.NotNullOrWhiteSpace(c, 64))
                .Distinct(StringComparer.Ordinal)];
        }

        SetUpdated(now);
    }

    public void UpdateQuota(TenantQuota quota, DateTimeOffset now)
    {
        Quota = TenantQuota.Create(quota);
        SetUpdated(now);
    }

    public void Suspend(DateTimeOffset now)
    {
        if (Status == TenantStatus.Suspended)
        {
            throw new BusinessRuleViolationException("Tenant is already suspended.", ErrorCodes.ResourceConflict);
        }

        Status = TenantStatus.Suspended;
        SetUpdated(now);
        AddDomainEvent(new TenantSuspendedDomainEvent(Guid.CreateVersion7(), Id, now));
    }

    public void Activate(DateTimeOffset now)
    {
        if (Status == TenantStatus.Active)
        {
            throw new BusinessRuleViolationException("Tenant is already active.", ErrorCodes.ResourceConflict);
        }

        Status = TenantStatus.Active;
        SetUpdated(now);
        AddDomainEvent(new TenantActivatedDomainEvent(Guid.CreateVersion7(), Id, now));
    }
}
