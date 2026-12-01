using System.Text.Json;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Common.Behaviors;

public sealed class IdempotencyBehavior<TRequest, TResponse>(
    ITenantContext tenantContext,
    IIdempotencyStore store,
    IIdempotencyScope scope,
    JsonSerializerOptions jsonOptions)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : IIdempotentCommand
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var credentialId = tenantContext.CallerIdentity;
        var lease = await store.TryAcquireOrGetAsync(
            tenantId,
            credentialId,
            request.IdempotencyKey,
            request.PayloadFingerprint,
            cancellationToken);

        if (!lease.Acquired)
        {
            if (!string.Equals(lease.PayloadFingerprint, request.PayloadFingerprint, StringComparison.Ordinal))
            {
                throw DomainValidationException.IdempotencyKeyReused(request.IdempotencyKey);
            }

            if (lease.Status == IdempotencyStatus.Completed)
            {
                return JsonSerializer.Deserialize<TResponse>(lease.ResponseJson!, jsonOptions)!;
            }

            throw ConflictException.IdempotencyInProgress(request.IdempotencyKey);
        }

        scope.BindActiveRecord(lease.RecordId);
        try
        {
            return await next();
        }
        catch
        {
            await store.ReleaseInProgressAsync(lease.RecordId, CancellationToken.None);
            throw;
        }
        finally
        {
            scope.Clear();
        }
    }
}
