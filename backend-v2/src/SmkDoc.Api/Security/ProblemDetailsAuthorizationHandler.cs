using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace SmkDoc.Api.Security;

public sealed class ProblemDetailsAuthorizationHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden)
        {
            await ProblemDetailsWriter.WriteForbiddenAsync(
                context,
                "You do not have sufficient permissions to perform this operation.");
            return;
        }

        if (authorizeResult.Challenged)
        {
            await ProblemDetailsWriter.WriteUnauthorizedAsync(
                context,
                "Authentication credentials are missing, expired, or invalid.");
            return;
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }
}
