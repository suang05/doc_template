namespace SmkDoc.Api.Security;

public static class AuthorizationPolicies
{
    public const string AuthenticatedPortalUser = "AuthenticatedPortalUser";
    public const string RequireSuperAdmin = "RequireSuperAdmin";
    public const string RequireTenantAdmin = "RequireTenantAdmin";
    public const string CanManageTemplates = "CanManageTemplates";
    public const string CanManageDatasets = "CanManageDatasets";
    public const string CanGenerateDocuments = "CanGenerateDocuments";
}
