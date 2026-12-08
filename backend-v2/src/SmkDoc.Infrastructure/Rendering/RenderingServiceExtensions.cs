using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Rendering;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Messaging;
using SmkDoc.Infrastructure.Notifications;
using SmkDoc.Infrastructure.Persistence.ReadModels;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Security;

namespace SmkDoc.Infrastructure.Rendering;

[ExcludeFromCodeCoverage]
internal static class RenderingServiceExtensions
{
    public static IServiceCollection AddRenderingAndWorkerServices(
        this IServiceCollection services,
        bool allowMissingConnectionString)
    {
        // Cross-Module Zone 2 Readers
        services.AddScoped<IPublishedTemplateReader, CachedPublishedTemplateReader>();
        services.AddScoped<IFontCatalogReader, CachedFontCatalogReader>();
        services.AddScoped<ITenantWebhookReader>(sp => sp.GetRequiredService<TenantReadModel>());
        services.AddScoped<ITenantRetentionReader>(sp => sp.GetRequiredService<TenantReadModel>());

        // Rendering Persistence & ReadModels
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IDocumentJobRepository, DocumentJobRepository>();
        services.AddScoped<IGenerationLogRepository, GenerationLogRepository>();
        services.AddScoped<RenderingReadModel>();
        services.AddScoped<IDocumentReadModel>(sp => sp.GetRequiredService<RenderingReadModel>());
        services.AddScoped<IDocumentJobReadModel>(sp => sp.GetRequiredService<RenderingReadModel>());
        services.AddScoped<IGenerationLogReadModel>(sp => sp.GetRequiredService<RenderingReadModel>());

        // Rendering Engines & Synthesizer
        services.AddScoped<IDataBindingEngine, DataBindingEngine>();
        services.AddSingleton<IRenderEngine, HtmlRenderEngine>();
        services.AddSingleton<IRenderEngine, DocxRenderEngine>();
        services.AddSingleton<IRenderEngine, XlsxRenderEngine>();
        services.AddSingleton<IRenderEngineFactory, RenderEngineFactory>();
        services.AddScoped<IDocumentSynthesizer, DocumentSynthesizer>();
        services.AddScoped<IBatchJobProcessor, ScopedBatchJobProcessor>();

        // Messaging, Outbox & Retention
        services.AddScoped<PostgresDocumentJobQueue>();
        services.AddScoped<IDocumentJobQueue>(sp => sp.GetRequiredService<PostgresDocumentJobQueue>());
        services.AddScoped<IDocumentJobLeaseController>(sp => sp.GetRequiredService<PostgresDocumentJobQueue>());
        services.AddScoped<IEventBus, MediatROutboxEventBus>();
        services.AddSingleton<IOutboxClaimStore, PostgresOutboxClaimStore>();
        services.AddSingleton<IRetentionPurgeStore, PostgresRetentionPurgeStore>();

        // Outbound Gotenberg 8 HTTP Client (Polly v8 Bulkhead + Timeout + Jittered Retry + Circuit Breaker)
        services.AddHttpClient<IPdfRenderer, GotenbergPdfRenderer>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<GotenbergOptions>>().Value;
            var baseUrl = string.IsNullOrWhiteSpace(opts.BaseUrl) && allowMissingConnectionString
                ? "http://127.0.0.1:3000"
                : opts.BaseUrl;
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new InvalidOperationException("Required Gotenberg configuration 'Gotenberg:BaseUrl' is not configured.");
            }

            client.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(opts.TimeoutSeconds, 5, 120));
        })
        .AddResilienceHandler("gotenberg", (pipeline, context) =>
        {
            var opts = context.ServiceProvider.GetRequiredService<IOptions<GotenbergOptions>>().Value;
            var totalSeconds = Math.Clamp(opts.TimeoutSeconds, 5, 120);
            var attemptSeconds = Math.Clamp(totalSeconds / 2, 5, totalSeconds);
            pipeline.AddConcurrencyLimiter(new ConcurrencyLimiterOptions
            {
                PermitLimit = Math.Clamp(opts.MaxConcurrentRenders, 1, 32),
                QueueLimit = 16,
            });
            pipeline.AddTimeout(TimeSpan.FromSeconds(totalSeconds));
            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                BackoffType = DelayBackoffType.Exponential,
                Delay = TimeSpan.FromMilliseconds(500),
                UseJitter = true,
            });
            pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                SamplingDuration = TimeSpan.FromSeconds(30),
                FailureRatio = 0.5,
                MinimumThroughput = 10,
                BreakDuration = TimeSpan.FromSeconds(15),
            });
            pipeline.AddTimeout(TimeSpan.FromSeconds(attemptSeconds));
        });

        // Outbound SSRF-Pinned Webhook Client (ConnectCallback + AllowAutoRedirect = false + Per-Host Polly v8 Circuit Breaker)
        services.AddHttpClient<IWebhookDispatcher, HttpWebhookDispatcher>()
            .ConfigurePrimaryHttpMessageHandler(sp =>
            {
                var validator = sp.GetRequiredService<IConnectionHostValidator>();
                return new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                    ConnectCallback = async (ctx, ct) =>
                    {
                        IReadOnlyList<string> cidrs = [];
                        if (ctx.InitialRequestMessage.Options.TryGetValue(HttpWebhookDispatcher.AllowedCidrsOptionKey, out var configured))
                        {
                            cidrs = configured;
                        }

                        var pinnedIp = await validator.ResolveAndPinWebhookHostAsync(
                            ctx.DnsEndPoint.Host, ctx.DnsEndPoint.Port, cidrs, ct);

                        var socket = new Socket(pinnedIp.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                        try
                        {
                            await socket.ConnectAsync(pinnedIp, ctx.DnsEndPoint.Port, ct);
                            return new NetworkStream(socket, ownsSocket: true);
                        }
                        catch
                        {
                            socket.Dispose();
                            throw;
                        }
                    },
                };
            })
            .AddResilienceHandler("webhook", pipeline =>
            {
                pipeline.AddConcurrencyLimiter(new ConcurrencyLimiterOptions { PermitLimit = 8, QueueLimit = 32 });
                pipeline.AddTimeout(TimeSpan.FromSeconds(10));
                pipeline.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 2,
                    BackoffType = DelayBackoffType.Exponential,
                    Delay = TimeSpan.FromSeconds(1),
                    UseJitter = true,
                    ShouldHandle = args => ValueTask.FromResult(
                        args.Outcome.Exception is not SecurityViolationException
                        && HttpClientResiliencePredicates.IsTransient(args.Outcome)),
                });
                pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                {
                    SamplingDuration = TimeSpan.FromSeconds(30),
                    FailureRatio = 0.5,
                    MinimumThroughput = 5,
                    BreakDuration = TimeSpan.FromSeconds(60),
                });
                pipeline.AddTimeout(TimeSpan.FromSeconds(5));
            })
            .SelectPipelineByAuthority();

        // Async TLS SMTP Email Sender
        services.AddSingleton<IEmailSender, SmtpEmailSender>();

        return services;
    }
}
