using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;
using SmkDoc.Domain.Integration;
using SmkDoc.Domain.Rendering;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Persistence.Entities;

namespace SmkDoc.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext
{
    private readonly ITenantContext _tenantContext;

    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        ITenantContext tenantContext)
        : base(options)
    {
        _tenantContext = tenantContext;
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<User> Users => Set<User>();

    public DbSet<TenantMember> TenantMembers => Set<TenantMember>();

    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    public DbSet<Template> Templates => Set<Template>();

    public DbSet<TemplateVersion> TemplateVersions => Set<TemplateVersion>();

    public DbSet<Font> Fonts => Set<Font>();

    public DbSet<DataConnection> DataConnections => Set<DataConnection>();

    public DbSet<Dataset> Datasets => Set<Dataset>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<DocumentVersion> DocumentVersions => Set<DocumentVersion>();

    public DbSet<DocumentJob> DocumentJobs => Set<DocumentJob>();

    public DbSet<DocumentJobItem> DocumentJobItems => Set<DocumentJobItem>();

    public DbSet<GenerationLog> GenerationLogs => Set<GenerationLog>();

    public DbSet<RefreshTokenEntity> RefreshTokens => Set<RefreshTokenEntity>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public TenantId? CurrentTenantId => _tenantContext.TryGetTenantId();

    public bool IsControlPlane => _tenantContext.IsControlPlane;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        foreach (var clrType in modelBuilder.Model.GetEntityTypes().Select(e => e.ClrType))
        {
            if (typeof(IConcurrencyAware).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType)
                    .Property(nameof(IConcurrencyAware.Version))
                    .IsConcurrencyToken();
            }

            if (typeof(IMustHaveTenant).IsAssignableFrom(clrType))
            {
                ApplyTenantQueryFilter(modelBuilder, clrType);
            }
        }

        modelBuilder.Entity<AuditLog>().HasQueryFilter(a =>
            (a.TenantId != null && a.TenantId == CurrentTenantId) || IsControlPlane);
    }

    private void ApplyTenantQueryFilter(ModelBuilder modelBuilder, Type entityClrType)
    {
        var parameter = Expression.Parameter(entityClrType, "e");
        var tenantProp = Expression.Property(parameter, nameof(IMustHaveTenant.TenantId));
        var nullableTenantProp = Expression.Convert(tenantProp, typeof(TenantId?));
        var currentTenantProp = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
        var body = Expression.Equal(nullableTenantProp, currentTenantProp);
        var lambda = Expression.Lambda(body, parameter);

        modelBuilder.Entity(entityClrType).HasQueryFilter(lambda);
    }
}
