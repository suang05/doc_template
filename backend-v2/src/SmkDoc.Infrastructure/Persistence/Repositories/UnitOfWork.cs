using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Npgsql;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Entities;
using SmkDoc.Domain.Exceptions;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

/// <summary>
/// Single commit boundary persisting tracked EF Core mutations together with atomic Outbox messages
/// harvested by <see cref="Outbox.OutboxSaveChangesInterceptor"/>, translating storage conflicts
/// into domain/application exceptions.
/// </summary>
public sealed class UnitOfWork(AppDbContext dbContext) : IUnitOfWork
{
    public async Task<int> CommitAsync(CancellationToken ct)
    {
        try
        {
            var circularTemplates = FindPendingCircularTemplateInserts();
            if (circularTemplates.Count == 0)
            {
                return await dbContext.SaveChangesAsync(ct);
            }

            return await CommitCircularTemplateInsertsAsync(circularTemplates, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw PreconditionFailedException.VersionMismatch();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pgEx)
        {
            var errorCode = pgEx.ConstraintName is not null &&
                            pgEx.ConstraintName.Contains("slug", StringComparison.OrdinalIgnoreCase)
                ? ErrorCodes.DuplicateSlug
                : ErrorCodes.ResourceConflict;

            throw new ConflictException(
                "The operation conflicts with an existing resource or uniqueness constraint.",
                errorCode,
                pgEx);
        }
    }

    private List<(EntityEntry<Template> Entry, Guid VersionId, TemplateVersion? CurrentVersion)> FindPendingCircularTemplateInserts()
    {
        var addedVersionIds = dbContext.ChangeTracker
            .Entries<TemplateVersion>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity.Id)
            .ToHashSet();

        if (addedVersionIds.Count == 0)
        {
            return [];
        }

        return dbContext.ChangeTracker
            .Entries<Template>()
            .Where(e =>
                e.State == EntityState.Added &&
                e.Entity.CurrentVersionId.HasValue &&
                addedVersionIds.Contains(e.Entity.CurrentVersionId.Value))
            .Select(e => (e, e.Entity.CurrentVersionId!.Value, e.Entity.CurrentVersion))
            .ToList();
    }

    /// <summary>
    /// Breaks the mutual FK cycle between newly inserted <see cref="Template"/> (<c>current_version_id</c>)
    /// and <see cref="TemplateVersion"/> (<c>template_id</c>) inside a single ACID transaction so PostgreSQL
    /// persists the principal row, inserts child version/mapping rows, and links <c>current_version_id</c> atomically.
    /// </summary>
    private async Task<int> CommitCircularTemplateInsertsAsync(
        List<(EntityEntry<Template> Entry, Guid VersionId, TemplateVersion? CurrentVersion)> circularTemplates,
        CancellationToken ct)
    {
        async Task<int> ExecuteTwoPhaseAsync()
        {
            foreach (var (entry, _, _) in circularTemplates)
            {
                entry.Property(t => t.CurrentVersionId).CurrentValue = null;
                entry.Reference(t => t.CurrentVersion).CurrentValue = null;
            }

            var totalAffected = await dbContext.SaveChangesAsync(ct);

            foreach (var (entry, versionId, currentVersion) in circularTemplates)
            {
                entry.Property(t => t.CurrentVersionId).CurrentValue = versionId;
                entry.Property(t => t.CurrentVersionId).IsModified = true;
                entry.Reference(t => t.CurrentVersion).CurrentValue = currentVersion;
            }

            totalAffected += await dbContext.SaveChangesAsync(ct);
            return totalAffected;
        }

        if (dbContext.Database.CurrentTransaction is not null)
        {
            return await ExecuteTwoPhaseAsync();
        }

        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
            var affected = await ExecuteTwoPhaseAsync();
            await transaction.CommitAsync(ct);
            return affected;
        });
    }
}
