using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SmkDoc.Infrastructure.Configuration;

[ExcludeFromCodeCoverage]
public static class OptionsServiceExtensions
{
    public static IServiceCollection AddPlatformOptions(
        this IServiceCollection services,
        bool validateOnStart = true)
    {
        RegisterValidated<PostgresOptions>(services, PostgresOptions.SectionName, validateOnStart);
        RegisterValidated<RedisOptions>(services, RedisOptions.SectionName, validateOnStart);
        RegisterValidated<MinioOptions>(services, MinioOptions.SectionName, validateOnStart);
        RegisterValidated<GotenbergOptions>(services, GotenbergOptions.SectionName, validateOnStart);
        RegisterValidated<EncryptionOptions>(services, EncryptionOptions.SectionName, validateOnStart);
        RegisterValidated<AuthOptions>(services, AuthOptions.SectionName, validateOnStart);
        RegisterValidated<EgressPolicyOptions>(services, EgressPolicyOptions.SectionName, validateOnStart);
        RegisterValidated<ProxyOptions>(services, ProxyOptions.SectionName, validateOnStart);
        RegisterValidated<SmtpOptions>(services, SmtpOptions.SectionName, validateOnStart);
        RegisterValidated<WorkerOptions>(services, WorkerOptions.SectionName, validateOnStart);

        services.AddSingleton<IValidateOptions<PostgresOptions>, PostgresOptionsValidator>();
        services.AddSingleton<IValidateOptions<EncryptionOptions>, EncryptionOptionsValidator>();
        services.AddSingleton<IValidateOptions<AuthOptions>, AuthOptionsValidator>();
        services.AddSingleton<IValidateOptions<SmtpOptions>, SmtpOptionsValidator>();
        services.AddSingleton<IValidateOptions<WorkerOptions>, WorkerOptionsValidator>();

        return services;
    }

    private static void RegisterValidated<TOptions>(
        IServiceCollection services,
        string sectionName,
        bool validateOnStart)
        where TOptions : class
    {
        var builder = services
            .AddOptions<TOptions>()
            .BindConfiguration(sectionName)
            .ValidateDataAnnotations();

        if (validateOnStart)
        {
            builder.ValidateOnStart();
        }
    }
}
