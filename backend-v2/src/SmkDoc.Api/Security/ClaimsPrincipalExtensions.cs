using System.Security.Claims;

namespace SmkDoc.Api.Security;

public static class ClaimsPrincipalExtensions
{
    public static Guid GetRequiredUserId(this ClaimsPrincipal principal) =>
        principal.TryGetUserId()
        ?? throw new UnauthorizedAccessException("Authenticated user subject claim is missing.");

    public static Guid? TryGetUserId(this ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue("sub")
            ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    public static bool IsSuperAdmin(this ClaimsPrincipal principal) =>
        string.Equals(principal.FindFirstValue(AuthClaimTypes.SystemRole), "SuperAdmin", StringComparison.Ordinal)
        || principal.IsInRole("SuperAdmin");

    public static bool IsApiKeyPrincipal(this ClaimsPrincipal principal) =>
        string.Equals(principal.FindFirstValue(AuthClaimTypes.AuthChannel), AuthClaimTypes.ApiKeyChannel, StringComparison.Ordinal);

    public static string GetCallerEmailOrSubject(this ClaimsPrincipal principal) =>
        principal.FindFirstValue("email")
        ?? principal.FindFirstValue(ClaimTypes.Email)
        ?? principal.FindFirstValue("sub")
        ?? principal.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? "unknown";
}
