using System.Reflection;
using System.Text.RegularExpressions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Formatters;
using NetArchTest.Rules;
using SmkDoc.Api.Binders;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common;
using Xunit;

namespace SmkDoc.Tests.Architecture;

public sealed partial class ArchitectureFirewallTests
{
    private static readonly Assembly DomainAssembly = typeof(Entity<>).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(Application.ApplicationServiceExtensions).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(Infrastructure.InfrastructureServiceExtensions).Assembly;
    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;
    private static readonly Assembly WorkerAssembly = typeof(Worker.Program).Assembly;
    private static readonly Assembly MigratorAssembly = typeof(Migrator.Program).Assembly;

    private static readonly string[] Modules = ["Tenancy", "Identity", "Authoring", "Integration", "Rendering"];
    private static readonly string[] BannedSuffixes = ["Service", "Manager", "Helper", "Util", "Utils", "Utility", "Queries", "Wrapper", "Builder"];
    private static readonly string[] BannedGenericInterfaces = ["IRepository", "ISpecification"];
    private static readonly string[] RetiredTerms = ["Company", "ProjectId", "IMustHaveProject", "BreakGlass", "TemplateDraft"];
    private static readonly string[] StreamOnlyPortNames = ["IStoragePort", "IRenderEngine", "IPdfRenderer", "IDocumentSynthesizer"];

    [Fact]
    public void Rule01_Domain_Should_Not_Depend_On_Outer_Layers_Or_Infrastructure_Sdks()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "SmkDoc.Application",
                "SmkDoc.Infrastructure",
                "SmkDoc.Api",
                "SmkDoc.Worker",
                "SmkDoc.Migrator",
                "Microsoft.EntityFrameworkCore",
                "FluentValidation",
                "MediatR",
                "Npgsql",
                "Dapper",
                "StackExchange.Redis",
                "Minio")
            .GetResult();

        Assert.True(result.IsSuccessful, FormatViolations(result));
    }

    [Fact]
    public void Rule02_Application_Should_Not_Depend_On_Outer_Layers_Or_Orm_Sdks()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "SmkDoc.Infrastructure",
                "SmkDoc.Api",
                "SmkDoc.Worker",
                "SmkDoc.Migrator",
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Dapper",
                "StackExchange.Redis",
                "Minio")
            .GetResult();

        Assert.True(result.IsSuccessful, FormatViolations(result));
    }

    [Fact]
    public void Rule03_Infrastructure_Should_Not_Depend_On_Host_Projects()
    {
        var result = Types.InAssembly(InfrastructureAssembly)
            .ShouldNot()
            .HaveDependencyOnAny("SmkDoc.Api", "SmkDoc.Worker", "SmkDoc.Migrator")
            .GetResult();

        Assert.True(result.IsSuccessful, FormatViolations(result));
    }

    [Fact]
    public void Rule04_Worker_And_Migrator_Should_Not_Depend_On_Api()
    {
        var workerResult = Types.InAssembly(WorkerAssembly)
            .ShouldNot()
            .HaveDependencyOn("SmkDoc.Api")
            .GetResult();

        var migratorResult = Types.InAssembly(MigratorAssembly)
            .ShouldNot()
            .HaveDependencyOn("SmkDoc.Api")
            .GetResult();

        Assert.True(workerResult.IsSuccessful, FormatViolations(workerResult));
        Assert.True(migratorResult.IsSuccessful, FormatViolations(migratorResult));
    }

    [Fact]
    public void Rule05_Api_Outside_Composition_Root_Should_Not_Reference_Infrastructure_Or_Domain()
    {
        var result = Types.InAssembly(ApiAssembly)
            .That()
            .DoNotResideInNamespace("SmkDoc.Api.Extensions")
            .And()
            .DoNotHaveName("Program")
            .ShouldNot()
            .HaveDependencyOnAny("SmkDoc.Infrastructure", "SmkDoc.Domain")
            .GetResult();

        Assert.True(result.IsSuccessful, FormatViolations(result));
    }

    [Fact]
    public void Rule06_Modules_Should_Be_Isolated_Across_Domain_And_Application()
    {
        var violations = new List<string>();

        foreach (var module in Modules)
        {
            var otherDomainNamespaces = Modules
                .Where(m => !string.Equals(m, module, StringComparison.Ordinal))
                .Select(m => $"SmkDoc.Domain.{m}")
                .ToArray();

            var domainCheck = Types.InAssembly(DomainAssembly)
                .That()
                .ResideInNamespace($"SmkDoc.Domain.{module}")
                .ShouldNot()
                .HaveDependencyOnAny(otherDomainNamespaces)
                .GetResult();

            if (!domainCheck.IsSuccessful)
            {
                violations.Add($"Domain.{module}: {FormatViolations(domainCheck)}");
            }

            var appCheck = Types.InAssembly(ApplicationAssembly)
                .That()
                .ResideInNamespace($"SmkDoc.Application.Features.{module}")
                .ShouldNot()
                .HaveDependencyOnAny(otherDomainNamespaces)
                .GetResult();

            if (!appCheck.IsSuccessful)
            {
                violations.Add($"Application.Features.{module}: {FormatViolations(appCheck)}");
            }

            foreach (var otherModule in Modules.Where(m => !string.Equals(m, module, StringComparison.Ordinal)))
            {
                var crossSliceTypes = ApplicationAssembly.GetTypes()
                    .Where(t => t.Namespace is not null
                        && t.Namespace.StartsWith($"SmkDoc.Application.Features.{otherModule}", StringComparison.Ordinal)
                        && !t.Namespace.StartsWith($"SmkDoc.Application.Features.{otherModule}.Abstractions", StringComparison.Ordinal))
                    .Select(t => t.FullName!)
                    .ToArray();

                if (crossSliceTypes.Length == 0)
                {
                    continue;
                }

                var crossSliceCheck = Types.InAssembly(ApplicationAssembly)
                    .That()
                    .ResideInNamespace($"SmkDoc.Application.Features.{module}")
                    .ShouldNot()
                    .HaveDependencyOnAny(crossSliceTypes)
                    .GetResult();

                if (!crossSliceCheck.IsSuccessful)
                {
                    violations.Add($"Application.Features.{module} -> {otherModule} internal slice: {FormatViolations(crossSliceCheck)}");
                }
            }
        }

        ValidateRepositoryModuleIsolation(violations);

        Assert.Empty(violations);
    }

    private static void ValidateRepositoryModuleIsolation(List<string> violations)
    {
        var repositories = InfrastructureAssembly.GetTypes()
            .Where(t => t.IsClass
                && !t.IsAbstract
                && t.Namespace == "SmkDoc.Infrastructure.Persistence.Repositories"
                && t.Name.EndsWith("Repository", StringComparison.Ordinal));

        foreach (var repo in repositories)
        {
            var referencedModules = Modules
                .Where(module => !Types.InAssembly(InfrastructureAssembly)
                    .That()
                    .HaveName(repo.Name)
                    .ShouldNot()
                    .HaveDependencyOn($"SmkDoc.Domain.{module}")
                    .GetResult()
                    .IsSuccessful)
                .ToList();

            if (referencedModules.Count > 1)
            {
                violations.Add($"Infrastructure repository {repo.Name} references multiple domain modules: {string.Join(", ", referencedModules)}");
            }
        }
    }

    [Fact]
    public void Rule07_Controllers_Must_Be_Sealed_Authorized_ISender_Only_And_Never_Bind_Commands()
    {
        var controllers = ApiAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .ToList();

        Assert.NotEmpty(controllers);

        var violations = new List<string>();
        foreach (var controller in controllers)
        {
            ValidateController(controller, violations);
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Rule08_Handlers_Must_Be_Sealed_Have_Max_Five_Deps_No_ISender_And_Queries_No_WriteRepo()
    {
        var handlers = ApplicationAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && ImplementsMediatRHandler(t))
            .ToList();

        var violations = new List<string>();
        foreach (var handler in handlers)
        {
            ValidateHandler(handler, violations);
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Rule09_Domain_Entities_And_Aggregates_Must_Have_NonPublic_Setters()
    {
        var entityTypes = DomainAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && InheritsFromGenericType(t, typeof(Entity<>)))
            .ToList();

        Assert.NotEmpty(entityTypes);

        var violations = new List<string>();
        foreach (var type in entityTypes)
        {
            var publicSetters = type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.SetMethod is { IsPublic: true })
                .Select(p => $"{type.Name}.{p.Name}");

            violations.AddRange(publicSetters);
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Rule10_Domain_And_Application_Must_Not_Use_Banned_Type_Suffixes()
    {
        var types = DomainAssembly.GetTypes()
            .Concat(ApplicationAssembly.GetTypes())
            .Where(t => (t.IsPublic || t.IsNestedPublic) && !t.Name.StartsWith('<'));

        var violations = types
            .Where(t => BannedSuffixes.Any(s => t.Name.EndsWith(s, StringComparison.Ordinal))
                || BannedGenericInterfaces.Any(b =>
                    string.Equals(t.Name, b, StringComparison.Ordinal)
                    || t.Name.StartsWith($"{b}`", StringComparison.Ordinal)))
            .Select(t => t.FullName ?? t.Name)
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Rule11_Solution_Must_Not_Contain_Retired_Legacy_Identifiers()
    {
        Assembly[] assemblies =
        [
            DomainAssembly,
            ApplicationAssembly,
            InfrastructureAssembly,
            ApiAssembly,
            WorkerAssembly,
            MigratorAssembly,
        ];

        var violations = assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => !t.Name.StartsWith('<'))
            .Where(t => RetiredTerms.Any(term => t.Name.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .Select(t => t.FullName ?? t.Name)
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Rule12_Streaming_Ports_And_Renderers_Must_Not_Use_ByteArray()
    {
        var interfaces = DomainAssembly.GetTypes()
            .Concat(ApplicationAssembly.GetTypes())
            .Where(t => t.IsInterface && StreamOnlyPortNames.Contains(t.Name, StringComparer.Ordinal))
            .ToList();

        Assert.Contains(interfaces, i => i == typeof(IStoragePort));

        var violations = new List<string>();
        foreach (var iface in interfaces)
        {
            foreach (var method in iface.GetMethods())
            {
                if (ContainsByteArray(method.ReturnType)
                    || method.GetParameters().Any(p => ContainsByteArray(p.ParameterType)))
                {
                    violations.Add($"{iface.Name}.{method.Name}");
                }
            }
        }

        Assert.Empty(violations);
    }

    private static void ValidateController(Type controller, List<string> violations)
    {
        if (!controller.IsSealed)
        {
            violations.Add($"{controller.Name}: must be sealed");
        }

        var hasClassAuth = controller.GetCustomAttribute<AuthorizeAttribute>() is { Policy.Length: > 0 }
            || controller.GetCustomAttribute<AllowAnonymousAttribute>() is not null;

        var constructors = controller.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        foreach (var ctor in constructors)
        {
            var nonSenderParams = ctor.GetParameters()
                .Where(p => p.ParameterType != typeof(ISender))
                .Select(p => p.ParameterType.Name);

            foreach (var invalid in nonSenderParams)
            {
                violations.Add($"{controller.Name}: constructor must inject ISender only (found {invalid})");
            }
        }

        var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        foreach (var action in actions)
        {
            if (!hasClassAuth
                && action.GetCustomAttribute<AuthorizeAttribute>() is not { Policy.Length: > 0 }
                && action.GetCustomAttribute<AllowAnonymousAttribute>() is null)
            {
                violations.Add($"{controller.Name}.{action.Name}: missing [Authorize(Policy = ...)] or [AllowAnonymous]");
            }

            if (action.GetParameters().Any(p => typeof(IBaseRequest).IsAssignableFrom(p.ParameterType)))
            {
                violations.Add($"{controller.Name}.{action.Name}: must bind *Request contract, never MediatR IBaseRequest");
            }

            if (action.ReturnType == typeof(ProblemDetails) || action.ReturnType == typeof(Task<ProblemDetails>))
            {
                violations.Add($"{controller.Name}.{action.Name}: must not return ProblemDetails directly");
            }
        }
    }

    private static void ValidateHandler(Type handler, List<string> violations)
    {
        if (!handler.IsSealed)
        {
            violations.Add($"{handler.Name}: must be sealed");
        }

        var isQueryHandler = handler.Name.EndsWith("QueryHandler", StringComparison.Ordinal);
        foreach (var ctor in handler.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
        {
            var parameters = ctor.GetParameters();
            if (parameters.Length > 5)
            {
                violations.Add($"{handler.Name}: exceeds max 5 constructor dependencies ({parameters.Length})");
            }

            foreach (var param in parameters)
            {
                if (param.ParameterType == typeof(ISender) || param.ParameterType == typeof(IMediator))
                {
                    violations.Add($"{handler.Name}: must not inject ISender/IMediator");
                }

                if (isQueryHandler
                    && (param.ParameterType.Name.EndsWith("Repository", StringComparison.Ordinal)
                        || param.ParameterType == typeof(IUnitOfWork)))
                {
                    violations.Add($"{handler.Name}: QueryHandler must not inject write persistence dependency {param.ParameterType.Name}");
                }
            }
        }
    }

    private static bool ImplementsMediatRHandler(Type type) =>
        type.GetInterfaces().Any(i =>
            i.IsGenericType
            && (i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
                || i.GetGenericTypeDefinition() == typeof(IRequestHandler<>)));

    private static bool InheritsFromGenericType(Type type, Type openGenericBase)
    {
        var current = type.BaseType;
        while (current is not null)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == openGenericBase)
            {
                return true;
            }

            current = current.BaseType;
        }

        return false;
    }

    private static bool ContainsByteArray(Type type)
    {
        if (type == typeof(byte[]))
        {
            return true;
        }

        return type.IsGenericType && type.GetGenericArguments().Any(ContainsByteArray);
    }

    [Fact]
    public void Rule13_Source_Files_Should_Enforce_One_Public_Type_Per_File_And_Max_300_Lines()
    {
        var srcRoot = LocateBackendSrcDirectory();
        var violations = new List<string>();

        foreach (var filePath in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            var normalized = filePath.Replace('\\', '/');
            if (normalized.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
                || normalized.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
                || normalized.Contains("/Migrations/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var lines = File.ReadAllLines(filePath);
            var relativePath = Path.GetRelativePath(srcRoot, filePath);
            if (lines.Length > 300)
            {
                violations.Add($"{relativePath}: {lines.Length} LOC exceeds max 300 LOC ceiling");
            }

            var publicTypeCount = lines.Count(line => PublicTypeDeclarationRegex().IsMatch(line));
            if (publicTypeCount > 1)
            {
                violations.Add($"{relativePath}: declares {publicTypeCount} public types (must be 1 Public Type = 1 File)");
            }
        }

        Assert.True(violations.Count == 0, $"Violations: {string.Join("; ", violations)}");
    }

    [Fact]
    public void Rule14_Infrastructure_TopLevel_Folders_Should_Match_Canonical_Technical_Capabilities()
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "Caching",
            "Configuration",
            "ExternalData",
            "Health",
            "Messaging",
            "Notifications",
            "Observability",
            "Persistence",
            "Rendering",
            "Security",
            "Storage",
            "bin",
            "obj",
        };

        var infraRoot = Path.Combine(LocateBackendSrcDirectory(), "SmkDoc.Infrastructure");
        var unexpected = Directory.EnumerateDirectories(infraRoot)
            .Select(Path.GetFileName)
            .Where(name => name is not null && !allowed.Contains(name))
            .ToList();

        Assert.True(
            unexpected.Count == 0,
            $"Unexpected SmkDoc.Infrastructure top-level folders (must use canonical technical capabilities, not domain modules): {string.Join(", ", unexpected)}");
    }

    [Fact]
    public void Rule15_Handler_Handle_Methods_Should_Not_Exceed_40_Lines()
    {
        var appRoot = Path.Combine(LocateBackendSrcDirectory(), "SmkDoc.Application");
        var violations = new List<string>();

        foreach (var filePath in Directory.EnumerateFiles(appRoot, "*Handler.cs", SearchOption.AllDirectories))
        {
            var normalized = filePath.Replace('\\', '/');
            if (normalized.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
                || normalized.Contains("/bin/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var lines = File.ReadAllLines(filePath);
            var handleLines = MeasureHandleMethodLines(lines);
            if (handleLines > 40)
            {
                violations.Add($"{Path.GetFileName(filePath)}: Handle() is {handleLines} LOC (max 40 LOC)");
            }
        }

        Assert.True(violations.Count == 0, $"Violations: {string.Join("; ", violations)}");
    }

    private static int MeasureHandleMethodLines(string[] lines)
    {
        var start = Array.FindIndex(lines, line => HandleMethodSignatureRegex().IsMatch(line));
        if (start < 0)
        {
            return 0;
        }

        var depth = 0;
        var blockStarted = false;
        for (var i = start; i < lines.Length; i++)
        {
            var line = lines[i];
            var opens = line.Count(c => c == '{');
            var closes = line.Count(c => c == '}');
            if (opens > 0)
            {
                blockStarted = true;
            }

            depth += opens - closes;
            if (blockStarted && depth == 0)
            {
                return i - start + 1;
            }

            if (!blockStarted && line.Contains("=>", StringComparison.Ordinal) && line.TrimEnd().EndsWith(';'))
            {
                return i - start + 1;
            }
        }

        return lines.Length - start;
    }

    private static string LocateBackendSrcDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "SmkDoc.Infrastructure");
            if (Directory.Exists(candidate))
            {
                return Path.Combine(dir.FullName, "src");
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate backend-v2/src directory from test base path.");
    }

    [Fact]
    public void Rule16_Infrastructure_Cache_Operations_Must_Use_CacheKeys_Without_Smk_Prefix()
    {
        var infraRoot = Path.Combine(LocateBackendSrcDirectory(), "SmkDoc.Infrastructure");
        var violations = new List<string>();
        var configExceptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CachingServiceExtensions.cs",
            "RedisOptions.cs",
            "RedisRateLimitPolicyEvaluator.cs",
        };

        foreach (var filePath in EnumerateProductionCSharpFiles(infraRoot))
        {
            if (configExceptions.Contains(Path.GetFileName(filePath)))
            {
                continue;
            }

            var content = File.ReadAllText(filePath);
            var usesCache = content.Contains("hybridCache.", StringComparison.Ordinal)
                || content.Contains("distributedCache.", StringComparison.Ordinal);
            if (!usesCache)
            {
                continue;
            }

            var relativePath = Path.GetRelativePath(infraRoot, filePath);
            if (DoubleSmkCachePrefixRegex().IsMatch(content))
            {
                violations.Add($"{relativePath}: hardcodes 'smk:' cache prefix (Redis InstanceName already prepends 'smk:')");
            }

            if (!content.Contains("CacheKeys.", StringComparison.Ordinal))
            {
                violations.Add($"{relativePath}: must build cache keys via CacheKeys.* single source of truth");
            }
        }

        Assert.True(violations.Count == 0, $"Violations: {string.Join("; ", violations)}");
    }

    [Fact]
    public void Rule17_ForceRls_Entity_Queries_Must_Run_Inside_RlsQueryRunner_Or_Explicit_Transaction()
    {
        var infraRoot = Path.Combine(LocateBackendSrcDirectory(), "SmkDoc.Infrastructure");
        var targetDirs = new[]
        {
            Path.Combine(infraRoot, "Persistence", "Repositories"),
            Path.Combine(infraRoot, "Persistence", "ReadModels"),
            Path.Combine(infraRoot, "Caching"),
            Path.Combine(infraRoot, "ExternalData"),
        };

        var violations = new List<string>();
        foreach (var dir in targetDirs.Where(Directory.Exists))
        {
            foreach (var filePath in EnumerateProductionCSharpFiles(dir))
            {
                CollectUnwrappedRlsQueryViolations(infraRoot, filePath, violations);
            }
        }

        Assert.True(violations.Count == 0, $"Violations: {string.Join("; ", violations)}");
    }

    [Fact]
    public void Rule18_Api_Binary_And_Idempotent_Endpoints_Must_Declare_Strict_OpenApi_Contracts()
    {
        var controllers = ApiAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t));
        var violations = new List<string>();

        foreach (var controller in controllers)
        {
            var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            foreach (var action in actions)
            {
                ValidateOpenApiActionContract(controller.Name, action, violations);
            }
        }

        Assert.True(violations.Count == 0, $"Violations: {string.Join("; ", violations)}");
    }

    [Fact]
    public void Rule19_Application_Port_Interface_Methods_Must_Have_Production_Call_Sites()
    {
        var srcRoot = LocateBackendSrcDirectory();
        var sourceFiles = EnumerateProductionCSharpFiles(srcRoot)
            .Select(path => (Path: path, Content: File.ReadAllText(path)))
            .ToList();

        var portInterfaces = ApplicationAssembly.GetTypes()
            .Where(t => t.IsInterface && t.IsPublic && !t.IsGenericTypeDefinition)
            .OrderBy(t => t.FullName, StringComparer.Ordinal);

        Assembly[] prodAssemblies =
        [
            DomainAssembly,
            ApplicationAssembly,
            InfrastructureAssembly,
            ApiAssembly,
            WorkerAssembly,
            MigratorAssembly,
        ];
        var prodClasses = prodAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract)
            .ToList();

        var violations = new List<string>();
        foreach (var iface in portInterfaces)
        {
            var methods = iface.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName)
                .ToList();

            var declarationPattern = new Regex($@"\binterface\s+{Regex.Escape(iface.Name)}\b", RegexOptions.Compiled);
            var implementingTypePatterns = prodClasses
                .Where(c => iface.IsAssignableFrom(c))
                .Select(c => new Regex($@"\bclass\s+{Regex.Escape(c.Name)}\b", RegexOptions.Compiled))
                .ToList();

            var consumerFiles = sourceFiles
                .Where(f => !declarationPattern.IsMatch(f.Content)
                    && !implementingTypePatterns.Any(p => p.IsMatch(f.Content)))
                .ToList();

            foreach (var method in methods)
            {
                var callPattern = new Regex($@"\.\s*{Regex.Escape(method.Name)}\s*(?:\(|<)", RegexOptions.Compiled);
                var hasProductionCall = consumerFiles.Any(f => callPattern.IsMatch(f.Content));
                if (!hasProductionCall)
                {
                    violations.Add($"{iface.Name}.{method.Name} has no production call site in src/");
                }
            }
        }

        Assert.True(violations.Count == 0, $"Violations: {string.Join("; ", violations)}");
    }

    [Fact]
    public void Rule20_Registered_Di_Services_Must_Have_Production_Consumers()
    {
        var srcRoot = LocateBackendSrcDirectory();
        var sourceFiles = EnumerateProductionCSharpFiles(srcRoot)
            .Select(path => (Path: path, FileName: Path.GetFileName(path), Content: File.ReadAllText(path)))
            .ToList();

        var consumedTypeNames = CollectProductionConsumedServiceNames(sourceFiles);
        var frameworkHooks = new HashSet<string>(StringComparer.Ordinal)
        {
            "IHostedService",
            "IMiddleware",
            "IExceptionHandler",
            "IPipelineBehavior",
            "ISaveChangesInterceptor",
            "IHealthCheck",
            "IValidateOptions",
            "IOpenApiOperationTransformer",
            "IOpenApiDocumentTransformer",
            "IAuthorizationHandler",
            "IAuthorizationMiddlewareResultHandler",
            "IFusionCacheBackplane",
            "IAsyncActionFilter",
            "IAsyncResultFilter",
            "IConfigureOptions",
            "TenantRlsTransactionInterceptor",
            "TenantWriteEnforcementInterceptor",
            "OutboxSaveChangesInterceptor",
            "AuditSaveChangesInterceptor",
            "IdempotencySaveChangesInterceptor",
        };

        var violations = new List<string>();
        foreach (var extFile in sourceFiles.Where(f => f.FileName.EndsWith("ServiceExtensions.cs", StringComparison.Ordinal)))
        {
            foreach (Match match in DiRegistrationRegex().Matches(extFile.Content))
            {
                var serviceName = match.Groups[1].Value;
                var hasImplArg = match.Groups[2].Success && !string.IsNullOrWhiteSpace(match.Groups[2].Value);

                if (frameworkHooks.Contains(serviceName))
                {
                    continue;
                }

                // Concrete self-registration forwarded to one or more interface registrations in the same composition file
                var looksLikeInterface = serviceName.Length >= 2 && serviceName[0] == 'I' && char.IsUpper(serviceName[1]);
                if (!hasImplArg
                    && !looksLikeInterface
                    && extFile.Content.Contains($"GetRequiredService<{serviceName}>()", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!consumedTypeNames.Contains(serviceName))
                {
                    violations.Add($"{extFile.FileName}: registered DI service '{serviceName}' has no production consumer in src/");
                }
            }
        }

        Assert.True(violations.Count == 0, $"Violations: {string.Join("; ", violations)}");
    }

    private static HashSet<string> CollectProductionConsumedServiceNames(
        List<(string Path, string FileName, string Content)> sourceFiles)
    {
        var consumed = new HashSet<string>(StringComparer.Ordinal);
        Assembly[] prodAssemblies =
        [
            DomainAssembly,
            ApplicationAssembly,
            InfrastructureAssembly,
            ApiAssembly,
            WorkerAssembly,
            MigratorAssembly,
        ];

        foreach (var type in prodAssemblies.SelectMany(a => a.GetTypes()))
        {
            if (!type.IsClass || type.Name.EndsWith("ServiceExtensions", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var ctor in type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                foreach (var param in ctor.GetParameters())
                {
                    AddConsumedTypeNames(param.ParameterType, consumed);
                }
            }

            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (var param in method.GetParameters())
                {
                    AddConsumedTypeNames(param.ParameterType, consumed);
                }
            }
        }

        foreach (var file in sourceFiles.Where(f => !f.FileName.EndsWith("ServiceExtensions.cs", StringComparison.Ordinal)))
        {
            foreach (Match match in ServiceLocatorLookupRegex().Matches(file.Content))
            {
                consumed.Add(match.Groups[1].Value);
            }
        }

        return consumed;
    }

    private static void AddConsumedTypeNames(Type type, HashSet<string> consumed)
    {
        var baseName = type.Name;
        var tickIndex = baseName.IndexOf('`', StringComparison.Ordinal);
        consumed.Add(tickIndex > 0 ? baseName[..tickIndex] : baseName);

        if (type.IsGenericType)
        {
            foreach (var arg in type.GetGenericArguments())
            {
                AddConsumedTypeNames(arg, consumed);
            }
        }
    }

    private static void CollectUnwrappedRlsQueryViolations(string infraRoot, string filePath, List<string> violations)
    {
        var lines = File.ReadAllLines(filePath);
        var relativePath = Path.GetRelativePath(infraRoot, filePath);

        for (var i = 0; i < lines.Length; i++)
        {
            if (!MethodSignatureRegex().IsMatch(lines[i]))
            {
                continue;
            }

            var block = ExtractMethodBlock(lines, i, out var endIndex);
            if (RlsDbSetRegex().IsMatch(block)
                && EfAsyncQueryRegex().IsMatch(block)
                && !block.Contains("RlsQueryRunner.RunAsync", StringComparison.Ordinal)
                && !block.Contains("BeginTransactionAsync", StringComparison.Ordinal))
            {
                violations.Add($"{relativePath}:L{i + 1}: FORCE RLS DbSet query must execute inside RlsQueryRunner.RunAsync or explicit BeginTransactionAsync");
            }

            i = endIndex;
        }
    }

    private static string ExtractMethodBlock(string[] lines, int startIndex, out int endIndex)
    {
        var depth = 0;
        var blockStarted = false;
        for (var i = startIndex; i < lines.Length; i++)
        {
            var line = lines[i];
            var opens = line.Count(c => c == '{');
            var closes = line.Count(c => c == '}');
            if (opens > 0)
            {
                blockStarted = true;
            }

            depth += opens - closes;
            if ((blockStarted && depth == 0)
                || (!blockStarted && line.Contains("=>", StringComparison.Ordinal) && line.TrimEnd().EndsWith(';')))
            {
                endIndex = i;
                return string.Join('\n', lines[startIndex..(i + 1)]);
            }
        }

        endIndex = lines.Length - 1;
        return string.Join('\n', lines[startIndex..]);
    }

    private static void ValidateOpenApiActionContract(string controllerName, MethodInfo action, List<string> violations)
    {
        var hasIdempotency = action.GetParameters().Any(p => p.GetCustomAttribute<FromIdempotencyKeyAttribute>() is not null);
        if (hasIdempotency && action.GetCustomAttribute<RequestSizeLimitAttribute>() is null)
        {
            violations.Add($"{controllerName}.{action.Name}: [FromIdempotencyKey] endpoint must declare [RequestSizeLimit]");
        }

        var responseAttrs = action.GetCustomAttributes<ProducesResponseTypeAttribute>().ToList();
        var hasUntyped200 = responseAttrs.Any(a => a.StatusCode == 200 && a.Type == typeof(void));
        var declaredContentTypes = new MediaTypeCollection();
        foreach (var provider in action.GetCustomAttributes().OfType<IApiResponseMetadataProvider>())
        {
            if (provider.StatusCode == 200)
            {
                provider.SetContentTypes(declaredContentTypes);
            }
        }

        action.GetCustomAttribute<ProducesAttribute>()?.SetContentTypes(declaredContentTypes);
        var hasBinaryMediaType = declaredContentTypes.Any(ct =>
            ct.StartsWith("application/", StringComparison.OrdinalIgnoreCase)
            && !ct.Contains("json", StringComparison.OrdinalIgnoreCase));

        if (hasUntyped200 && !hasBinaryMediaType)
        {
            violations.Add($"{controllerName}.{action.Name}: untyped 200 response must declare explicit binary media type for OpenAPI 3.1 codegen");
        }
    }

    private static IEnumerable<string> EnumerateProductionCSharpFiles(string root) =>
        Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path =>
            {
                var normalized = path.Replace('\\', '/');
                return !normalized.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
                    && !normalized.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
                    && !normalized.Contains("/Migrations/", StringComparison.OrdinalIgnoreCase);
            });

    [GeneratedRegex(@"^\s*public\s+(?:sealed\s+|static\s+|abstract\s+|readonly\s+|partial\s+)*(?:class|record|struct|interface|enum)\s+\w+", RegexOptions.Compiled)]
    private static partial Regex PublicTypeDeclarationRegex();

    [GeneratedRegex(@"\bHandle\s*\(", RegexOptions.Compiled)]
    private static partial Regex HandleMethodSignatureRegex();

    [GeneratedRegex(@"""smk:(?:tpl|font|ds|auth|tenant|staged|rl):", RegexOptions.Compiled)]
    private static partial Regex DoubleSmkCachePrefixRegex();

    [GeneratedRegex(@"\bdbContext\.(?:Templates|TemplateVersions|Fonts|DataConnections|Datasets|Documents|DocumentVersions|DocumentJobs|DocumentJobItems|GenerationLogs|ApiKeys|AuditLogs)\b", RegexOptions.Compiled)]
    private static partial Regex RlsDbSetRegex();

    [GeneratedRegex(@"\.(?:SingleOrDefaultAsync|FirstOrDefaultAsync|ToListAsync|AnyAsync|CountAsync|SingleAsync|FirstAsync)\s*\(", RegexOptions.Compiled)]
    private static partial Regex EfAsyncQueryRegex();

    [GeneratedRegex(@"^\s*(?:public|private|internal|protected|async)\s+.*(?:Task|ValueTask).*\(", RegexOptions.Compiled)]
    private static partial Regex MethodSignatureRegex();

    [GeneratedRegex(@"\.Add(?:Scoped|Singleton|Transient|HttpClient)<\s*([A-Za-z0-9_]+)(?:\s*,\s*([A-Za-z0-9_]+))?\s*>", RegexOptions.Compiled)]
    private static partial Regex DiRegistrationRegex();

    [GeneratedRegex(@"Get(?:Required)?Services?<\s*([A-Za-z0-9_]+)\s*>", RegexOptions.Compiled)]
    private static partial Regex ServiceLocatorLookupRegex();

    private static string FormatViolations(TestResult result) =>
        $"Violations: {string.Join(", ", result.FailingTypeNames ?? [])}";
}
