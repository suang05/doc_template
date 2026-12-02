using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;
using SmkDoc.Infrastructure.Persistence;

namespace SmkDoc.Migrator;

public sealed partial class SuperAdminBootstrapRunner(
    AppDbContext dbContext,
    ITenantScope tenantScope,
    IPasswordHasher passwordHasher,
    TimeProvider timeProvider,
    ILogger<SuperAdminBootstrapRunner> logger) : ISuperAdminBootstrapRunner
{
    public async Task SeedIfEmptyAsync(BootstrapOptions options, CancellationToken ct)
    {
        var exists = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.SystemRole == SystemRole.SuperAdmin, ct);

        if (exists)
        {
            LogSuperAdminAlreadyExists(logger);
            return;
        }

        var now = timeProvider.GetUtcNow();
        var email = EmailAddress.Create(options.AdminEmail);
        var passwordHash = passwordHasher.Hash(options.AdminPassword);

        using var scope = tenantScope.BeginControlPlaneScope("system:bootstrap", ActorType.System);
        var admin = User.Create(email, passwordHash, options.AdminDisplayName, SystemRole.SuperAdmin, now);
        dbContext.Users.Add(admin);

        await dbContext.SaveChangesAsync(ct);
        LogSuperAdminSeeded(logger, email.Value);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Initial SuperAdmin already exists; bootstrap skipped.")]
    private static partial void LogSuperAdminAlreadyExists(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Bootstrapped initial SuperAdmin account '{Email}'.")]
    private static partial void LogSuperAdminSeeded(ILogger logger, string email);
}
