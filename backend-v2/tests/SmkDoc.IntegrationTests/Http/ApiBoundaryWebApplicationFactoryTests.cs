using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Persistence.Entities;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Http;

[Collection("PostgresIntegration")]
public sealed class ApiBoundaryWebApplicationFactoryTests(PostgresIntegrationFixture pgFixture) : IAsyncLifetime, IDisposable
{
    private static readonly string TestJwtSigningKey = Convert.ToBase64String(Enumerable.Range(10, 32).Select(i => (byte)i).ToArray());
    private static readonly string TestApiKeyPepper = Convert.ToBase64String(Enumerable.Range(50, 32).Select(i => (byte)i).ToArray());
    private const string TestJwtIssuer = "smk-doc-test-issuer";
    private const string TestJwtAudience = "smk-doc-test-audience";

    private readonly IContainer _redisContainer = new ContainerBuilder("redis:7-alpine")
        .WithPortBinding(6379, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(6379))
        .Build();

    private ApiTestWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await pgFixture.ResetDatabaseAsync();
        await _redisContainer.StartAsync();

        var redisEndpoint = $"{_redisContainer.Hostname}:{_redisContainer.GetMappedPublicPort(6379)}";
        var keyV1 = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        _factory = new ApiTestWebApplicationFactory(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", pgFixture.AppConnectionString);
            builder.UseSetting("ConnectionStrings:MigratorConnection", pgFixture.MigratorConnectionString);
            builder.UseSetting("Redis:ConnectionString", redisEndpoint);
            builder.UseSetting("Redis:InstanceName", "smk:");
            builder.UseSetting("Minio:Endpoint", "127.0.0.1:9000");
            builder.UseSetting("Minio:AccessKey", "test-access-key");
            builder.UseSetting("Minio:SecretKey", "test-secret-key");
            builder.UseSetting("Minio:BucketName", "smk-artifacts");
            builder.UseSetting("Minio:UseSsl", "false");
            builder.UseSetting("Gotenberg:BaseUrl", "http://127.0.0.1:3000");
            builder.UseSetting("Gotenberg:MaxConcurrentRenders", "4");
            builder.UseSetting("Gotenberg:TimeoutSeconds", "30");
            builder.UseSetting("Security:Encryption:ActiveKeyId", "v1");
            builder.UseSetting("Security:Encryption:KeyRing:v1", keyV1);
            builder.UseSetting("Security:Auth:ApiKeyHmacPepper", TestApiKeyPepper);
            builder.UseSetting("Security:Auth:JwtSigningKey", TestJwtSigningKey);
            builder.UseSetting("Security:Auth:JwtIssuer", TestJwtIssuer);
            builder.UseSetting("Security:Auth:JwtAudience", TestJwtAudience);
            builder.UseSetting("Security:Auth:AccessTokenMinutes", "15");
            builder.UseSetting("Security:Auth:RefreshTokenDays", "7");
        });

        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });
    }

    public void Dispose()
    {
        _client?.Dispose();
        _factory?.Dispose();
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        await _redisContainer.DisposeAsync();
    }

    [Fact]
    public async Task HealthLive_Returns_200_Ok()
    {
        using var response = await _client.GetAsync(new Uri("/health/live", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task UnknownRoute_Returns_404_Rfc9457_ProblemJson_With_TraceId()
    {
        using var response = await _client.GetAsync(new Uri("/api/v1/does-not-exist", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var doc = await ParseJsonAsync(response);
        Assert.Equal("NOT_FOUND", doc.RootElement.GetProperty("errorCode").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task UnsupportedContentType_Returns_415_Rfc9457_ProblemJson()
    {
        using var content = new StringContent("plain text body", Encoding.UTF8, "text/plain");
        using var response = await _client.PostAsync(new Uri("/api/v1/auth/login", UriKind.Relative), content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var doc = await ParseJsonAsync(response);
        Assert.Equal("UNSUPPORTED_MEDIA_TYPE", doc.RootElement.GetProperty("errorCode").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task MalformedJsonBody_Returns_400_Rfc9457_ProblemJson()
    {
        using var content = new StringContent("{not-valid-json", Encoding.UTF8, "application/json");
        using var response = await _client.PostAsync(new Uri("/api/v1/auth/login", UriKind.Relative), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var doc = await ParseJsonAsync(response);
        Assert.Equal("MALFORMED_REQUEST", doc.RootElement.GetProperty("errorCode").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task MissingRequiredBodyFields_Returns_422_ValidationFailed_With_Rfc6901_Pointers()
    {
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var response = await _client.PostAsync(new Uri("/api/v1/auth/login", UriKind.Relative), content);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var doc = await ParseJsonAsync(response);
        Assert.Equal("VALIDATION_FAILED", doc.RootElement.GetProperty("errorCode").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));
        var errors = doc.RootElement.GetProperty("errors");
        Assert.True(errors.GetArrayLength() >= 2);
        var pointers = errors.EnumerateArray().Select(e => e.GetProperty("pointer").GetString()).ToList();
        Assert.Contains("/email", pointers);
        Assert.Contains("/password", pointers);
    }

    [Fact]
    public async Task IfMatch_Missing_Returns_428_And_Stale_Returns_412_Rfc9457_ProblemJson()
    {
        var now = TimeProvider.System.GetUtcNow();
        var tenant = Tenant.Create(TenantSlug.Create("http-ifmatch"), "HTTP IfMatch Tenant", quota: null, now);
        var user = User.Create(
            EmailAddress.Create("ifmatch-admin@example.com"),
            "hashed-password-placeholder",
            "IfMatch Admin",
            SystemRole.SuperAdmin,
            now);
        var tplId = TemplateId.New();
        var template = Template.CreateWithId(
            tplId,
            new TemplateCreationInput
            {
                TenantId = tenant.Id,
                Slug = TemplateSlug.Create("ifmatch-tpl"),
                Name = "IfMatch Template",
                InitialVersion = new TemplateVersionCreationInput
                {
                    Format = TemplateFormat.Html,
                    StorageKey = $"tenants/{tenant.Id.Value:D}/templates/{tplId.Value:D}/v1/template.html",
                    Sha256 = Sha256Hash.Create(new string('5', 64)),
                    VariableSchemaJson = "{}",
                },
            },
            now);

        await using (var migDb = pgFixture.CreateMigratorDbContext())
        {
            migDb.Tenants.Add(tenant);
            migDb.Users.Add(user);
            migDb.Templates.Add(template);
            await migDb.SaveChangesAsync();
        }

        var token = MintPortalJwt(user.Id.Value);

        // 1. Missing If-Match -> 428 PRECONDITION_REQUIRED
        using var missingReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/templates/{tplId.Value:D}")
        {
            Content = new StringContent("""{"name":"Renamed"}""", Encoding.UTF8, "application/json"),
        };
        missingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        missingReq.Headers.Add("Tenant-Id", tenant.Id.Value.ToString("D"));

        using var missingResp = await _client.SendAsync(missingReq);
        Assert.Equal(HttpStatusCode.PreconditionRequired, missingResp.StatusCode);
        Assert.Equal("application/problem+json", missingResp.Content.Headers.ContentType?.MediaType);
        using var missingDoc = await ParseJsonAsync(missingResp);
        Assert.Equal("PRECONDITION_REQUIRED", missingDoc.RootElement.GetProperty("errorCode").GetString());

        // 2. Stale If-Match -> 412 PRECONDITION_FAILED
        using var staleReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/templates/{tplId.Value:D}")
        {
            Content = new StringContent("""{"name":"Renamed"}""", Encoding.UTF8, "application/json"),
        };
        staleReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        staleReq.Headers.Add("Tenant-Id", tenant.Id.Value.ToString("D"));
        staleReq.Headers.TryAddWithoutValidation("If-Match", "\"999\"");

        using var staleResp = await _client.SendAsync(staleReq);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleResp.StatusCode);
        Assert.Equal("application/problem+json", staleResp.Content.Headers.ContentType?.MediaType);
        using var staleDoc = await ParseJsonAsync(staleResp);
        Assert.Equal("PRECONDITION_FAILED", staleDoc.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task MultipartEndpoint_JsonContentType_Returns_415_Rfc9457_ProblemJson()
    {
        var now = TimeProvider.System.GetUtcNow();
        var tenant = Tenant.Create(TenantSlug.Create("http-multipart"), "HTTP Multipart Tenant", quota: null, now);
        var user = User.Create(
            EmailAddress.Create("multipart-admin@example.com"),
            "hashed-password-placeholder",
            "Multipart Admin",
            SystemRole.SuperAdmin,
            now);

        await using (var migDb = pgFixture.CreateMigratorDbContext())
        {
            migDb.Tenants.Add(tenant);
            migDb.Users.Add(user);
            await migDb.SaveChangesAsync();
        }

        var token = MintPortalJwt(user.Id.Value);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/staged-templates")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Tenant-Id", tenant.Id.Value.ToString("D"));

        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var doc = await ParseJsonAsync(response);
        Assert.Equal("UNSUPPORTED_MEDIA_TYPE", doc.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task ManagementUser_DeactivateAndActivate_Should_BlockAndRestoreJwtImmediately()
    {
        var now = TimeProvider.System.GetUtcNow();
        var admin = User.Create(
            EmailAddress.Create("superadmin-lifecycle@example.com"),
            "hashed-password-placeholder",
            "Lifecycle Admin",
            SystemRole.SuperAdmin,
            now);
        var target = User.Create(
            EmailAddress.Create("target-lifecycle@example.com"),
            "hashed-password-placeholder",
            "Lifecycle Target",
            SystemRole.SuperAdmin,
            now);

        const string rawRefreshToken = "lifecycle-refresh-token-secret-value-0123456789";
        var tokenHashHex = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawRefreshToken)));

        await using (var migDb = pgFixture.CreateMigratorDbContext())
        {
            migDb.Users.AddRange(admin, target);
            migDb.RefreshTokens.Add(new RefreshTokenEntity
            {
                Id = Guid.CreateVersion7(),
                UserId = target.Id,
                FamilyId = Guid.CreateVersion7(),
                TokenHash = tokenHashHex,
                ExpiresAt = now.AddDays(7),
                CreatedAt = now,
            });
            await migDb.SaveChangesAsync();
        }

        var adminToken = MintPortalJwt(admin.Id.Value);
        var targetToken = MintPortalJwt(target.Id.Value);

        // 1. Deactivate target user -> 200 OK, isActive == false
        using var deactivateReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/management/users/{target.Id.Value:D}:deactivate");
        deactivateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var deactivateResp = await _client.SendAsync(deactivateReq);
        Assert.Equal(HttpStatusCode.OK, deactivateResp.StatusCode);
        using var deactivateDoc = await ParseJsonAsync(deactivateResp);
        Assert.False(deactivateDoc.RootElement.GetProperty("data").GetProperty("isActive").GetBoolean());

        // 1b. Repeated deactivate on already-inactive user -> 409 RESOURCE_CONFLICT
        using var repeatDeactivateReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/management/users/{target.Id.Value:D}:deactivate");
        repeatDeactivateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var repeatDeactivateResp = await _client.SendAsync(repeatDeactivateReq);
        Assert.Equal(HttpStatusCode.Conflict, repeatDeactivateResp.StatusCode);

        // 2. Target user's existing JWT is immediately blocked (Tier A 0ms staleness) -> 401 UNAUTHORIZED
        using var blockedReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/management/users");
        blockedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", targetToken);
        using var blockedResp = await _client.SendAsync(blockedReq);
        Assert.Equal(HttpStatusCode.Unauthorized, blockedResp.StatusCode);

        // 2b. Target user's pre-existing refresh token was revoked on deactivation -> 401 UNAUTHORIZED
        using var refreshContent = new StringContent($$"""{"refreshToken":"{{rawRefreshToken}}"}""", Encoding.UTF8, "application/json");
        using var refreshResp = await _client.PostAsync(new Uri("/api/v1/auth/refresh", UriKind.Relative), refreshContent);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshResp.StatusCode);

        // 3. Re-activate target user -> 200 OK, isActive == true
        using var activateReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/management/users/{target.Id.Value:D}:activate");
        activateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var activateResp = await _client.SendAsync(activateReq);
        Assert.Equal(HttpStatusCode.OK, activateResp.StatusCode);
        using var activateDoc = await ParseJsonAsync(activateResp);
        Assert.True(activateDoc.RootElement.GetProperty("data").GetProperty("isActive").GetBoolean());

        // 3b. Even after re-activation, the refresh token revoked during deactivation stays revoked -> 401 UNAUTHORIZED
        using var refreshAfterActivateContent = new StringContent($$"""{"refreshToken":"{{rawRefreshToken}}"}""", Encoding.UTF8, "application/json");
        using var refreshAfterActivateResp = await _client.PostAsync(new Uri("/api/v1/auth/refresh", UriKind.Relative), refreshAfterActivateContent);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterActivateResp.StatusCode);

        // 4. Target user's JWT works again -> 200 OK
        using var restoredReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/management/users");
        restoredReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", targetToken);
        using var restoredResp = await _client.SendAsync(restoredReq);
        Assert.Equal(HttpStatusCode.OK, restoredResp.StatusCode);
    }

    [Fact]
    public async Task Authenticated_DataPlane_Request_Without_TenantId_Returns_400_TenantContextRequired()
    {
        var user = User.Create(
            EmailAddress.Create("admin-http@example.com"),
            "hashed-password-placeholder",
            "HTTP Boundary Admin",
            SystemRole.SuperAdmin,
            TimeProvider.System.GetUtcNow());

        await using (var migDb = pgFixture.CreateMigratorDbContext())
        {
            migDb.Users.Add(user);
            await migDb.SaveChangesAsync();
        }

        var token = MintPortalJwt(user.Id.Value);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/templates");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var doc = await ParseJsonAsync(response);
        Assert.Equal("TENANT_CONTEXT_REQUIRED", doc.RootElement.GetProperty("errorCode").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));
    }

    private static string MintPortalJwt(Guid userId)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestJwtSigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim("sub", userId.ToString("D")),
            new Claim("auth_channel", "portal_jwt"),
            new Claim(ClaimTypes.Role, "SuperAdmin"),
        };

        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        var jwt = new JwtSecurityToken(
            issuer: TestJwtIssuer,
            audience: TestJwtAudience,
            claims: claims,
            notBefore: nowUtc.AddMinutes(-1),
            expires: nowUtc.AddMinutes(10),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    private static async Task<JsonDocument> ParseJsonAsync(HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(raw);
    }

    private sealed class ApiTestWebApplicationFactory(Action<IWebHostBuilder> configure) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => configure(builder);
    }
}
