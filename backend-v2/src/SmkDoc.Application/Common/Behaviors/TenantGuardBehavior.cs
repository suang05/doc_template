using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Common.Behaviors;

public sealed class TenantGuardBehavior<TRequest, TResponse>(ITenantContext tenantContext)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    private static readonly bool IsAllowAnonymous =
        typeof(TRequest).IsDefined(typeof(AllowAnonymousTenantAttribute), inherit: false);

    private static readonly bool IsControlPlane =
        typeof(TRequest).IsDefined(typeof(ControlPlaneRequestAttribute), inherit: false);

    public Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (IsAllowAnonymous)
        {
            return next();
        }

        if (IsControlPlane)
        {
            if (!tenantContext.IsControlPlane)
            {
                throw TenantContextNotResolvedException.MissingControlPlaneScope();
            }

            return next();
        }

        _ = tenantContext.GetRequiredTenantId();
        return next();
    }
}
