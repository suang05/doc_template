namespace SmkDoc.Api.Security;

public static class AuthClaimTypes
{
    public const string AuthChannel = "auth_channel";
    public const string PortalJwtChannel = "portal_jwt";
    public const string ApiKeyChannel = "api_key";

    public const string SystemRole = "system_role";
    public const string TenantRole = "tenant_role";

    public const string ApiKeyId = "api_key_id";
    public const string ApiKeyTenantId = "api_key_tenant_id";
    public const string ApiKeyPrefix = "api_key_prefix";
    public const string ApiKeyScope = "api_key_scope";

    public const string SmartScheme = "SmartAuth";
    public const string ApiKeyScheme = "ApiKey";
    public const string BearerScheme = "Bearer";
}
