namespace SmkDoc.Api.Security;

public static class RateLimitPolicies
{
    public const string AuthLogin = "auth-login";
    public const string AuthRefresh = "auth-refresh";
    public const string AuthoringUpload = "authoring-upload";
    public const string IntegrationProbe = "integration-probe";
    public const string RenderingSync = "rendering-sync";
    public const string RenderingPreview = "rendering-preview";
    public const string RenderingBatch = "rendering-batch";
}
