using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Interceptors;

public sealed class AuditSaveChangesInterceptor(
    ITenantContext tenantContext,
    TimeProvider timeProvider) : SaveChangesInterceptor
{
    private static readonly string[] SecretKeywords =
    [
        "password",
        "secret",
        "token",
        "hash",
        "connectionstring",
        "pepper",
        "key",
    ];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            AppendAuditLogs(eventData.Context);
        }

        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            AppendAuditLogs(eventData.Context);
        }

        return result;
    }

    private void AppendAuditLogs(DbContext context)
    {
        var entries = context.ChangeTracker
            .Entries()
            .Where(e => (e.Entity is IConcurrencyAware or TenantMember)
                && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        if (entries.Count == 0)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var traceId = Activity.Current?.Id;
        var auditSet = context.Set<AuditLog>();

        foreach (var entry in entries)
        {
            var auditLog = CreateAuditLog(entry, traceId, now);
            auditSet.Add(auditLog);
        }
    }

    private AuditLog CreateAuditLog(EntityEntry entry, string? traceId, DateTimeOffset now)
    {
        var tenantId = (entry.Entity as IMustHaveTenant)?.TenantId ?? tenantContext.TryGetTenantId();
        var entityName = entry.Metadata.ClrType.Name;
        var primaryKey = ExtractPrimaryKey(entry);
        var changedFields = ExtractSafeChangedPropertyNames(entry);
        var metadataJson = changedFields.Count > 0
            ? JsonSerializer.Serialize(new { changedFields }, PlatformJsonOptions.Default)
            : null;

        return AuditLog.Create(
            new AuditLogEntry
            {
                TenantId = tenantId,
                ActorId = tenantContext.ActorId,
                ActorType = tenantContext.ActorType,
                CallerIdentity = tenantContext.CallerIdentity,
                Action = $"{entityName}.{entry.State}",
                ResourceType = entityName,
                ResourceId = primaryKey,
                TraceId = traceId,
                MetadataJson = metadataJson,
            },
            now);
    }

    private static string ExtractPrimaryKey(EntityEntry entry)
    {
        var keyProps = entry.Metadata.FindPrimaryKey()?.Properties;
        if (keyProps is null || keyProps.Count == 0)
        {
            return "unknown";
        }

        var parts = keyProps.Select(p => entry.Property(p.Name).CurrentValue?.ToString() ?? "null");
        return string.Join(":", parts);
    }

    private static List<string> ExtractSafeChangedPropertyNames(EntityEntry entry)
    {
        if (entry.State != EntityState.Modified)
        {
            return [];
        }

        return [.. entry.Properties
            .Where(p => p.IsModified && !IsSecretProperty(p.Metadata.Name))
            .Select(p => p.Metadata.Name)];
    }

    internal static bool IsSecretProperty(string propertyName) =>
        SecretKeywords.Any(k => propertyName.Contains(k, StringComparison.OrdinalIgnoreCase));
}
