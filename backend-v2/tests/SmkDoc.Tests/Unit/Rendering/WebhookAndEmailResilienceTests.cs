using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Application.Features.Rendering.DownloadDocumentJobArchive;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Notifications;
using SmkDoc.Infrastructure.Rendering;
using SmkDoc.Infrastructure.Security;
using SmkDoc.Infrastructure.Storage;
using SmkDoc.Worker.Workers;
using Xunit;

namespace SmkDoc.Tests.Unit.Rendering;

public sealed class WebhookAndEmailResilienceTests
{
    [Fact]
    public async Task HttpWebhookDispatcher_Should_Sign_Timestamp_And_Body_With_HmacSha256_Headers()
    {
        var fixedNow = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
        HttpRequestMessage? captured = null;
        string? capturedBody = null;

        using var stubHandler = new StubHttpMessageHandler(async (req, ct) =>
        {
            captured = req;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        using var client = new HttpClient(stubHandler);
        var dispatcher = new HttpWebhookDispatcher(client, new FakeTimeProvider(fixedNow), NullLogger<HttpWebhookDispatcher>.Instance);

        const string payload = """{"jobId":"123","status":"Succeeded"}""";
        const string secret = "super-secret-webhook-key-32bytes!";
        await dispatcher.DispatchAsync(
            new WebhookDispatchRequest
            {
                CallbackUrl = new Uri("https://hooks.customer.example/smkdoc"),
                EventType = "document_job.completed",
                PayloadJson = payload,
                HmacSecret = secret,
                AllowedEgressCidrs = [],
            },
            CancellationToken.None);

        Assert.NotNull(captured);
        Assert.Equal(payload, capturedBody);
        Assert.Equal("document_job.completed", captured!.Headers.GetValues("X-SmkDoc-Event").Single());
        Assert.False(string.IsNullOrWhiteSpace(captured.Headers.GetValues("X-SmkDoc-Delivery-Id").Single()));

        var sigHeader = captured.Headers.GetValues("X-SmkDoc-Signature").Single();
        var expectedHex = Convert.ToHexStringLower(
            HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(secret),
                Encoding.UTF8.GetBytes($"{fixedNow.ToUnixTimeSeconds()}.{payload}")));
        Assert.Equal($"t={fixedNow.ToUnixTimeSeconds()},v1={expectedHex}", sigHeader);
    }

    [Fact]
    public async Task ConnectionHostValidator_ResolveAndPinWebhookHostAsync_Should_Block_Internal_And_Allow_Cidr()
    {
        var dns = Substitute.For<IDnsAddressResolver>();
        dns.ResolveAsync("imds.evil", Arg.Any<CancellationToken>())
            .Returns([IPAddress.Parse("169.254.169.254")]);
        dns.ResolveAsync("corp.internal", Arg.Any<CancellationToken>())
            .Returns([IPAddress.Parse("10.20.30.40")]);

        var validator = new ConnectionHostValidator(
            Substitute.For<ITenantEgressCidrReader>(),
            dns,
            Options.Create(new EgressPolicyOptions { AllowPrivateNetworkInDev = false }),
            NullLogger<ConnectionHostValidator>.Instance);

        var imdsEx = await Assert.ThrowsAsync<SecurityViolationException>(() =>
            validator.ResolveAndPinWebhookHostAsync("imds.evil", 443, ["10.20.0.0/16"], CancellationToken.None));
        Assert.Equal(ErrorCodes.EgressDenied, imdsEx.ErrorCode);

        await Assert.ThrowsAsync<SecurityViolationException>(() =>
            validator.ResolveAndPinWebhookHostAsync("corp.internal", 443, [], CancellationToken.None));

        var pinned = await validator.ResolveAndPinWebhookHostAsync("corp.internal", 443, ["10.20.0.0/16"], CancellationToken.None);
        Assert.Equal(IPAddress.Parse("10.20.30.40"), pinned);
    }

    [Fact]
    public async Task RewindingStreamContent_Should_Rewind_HybridSpoolStream_On_Polly_Retry_Attempts()
    {
        var payload = Encoding.UTF8.GetBytes("<html><body>Retryable Gotenberg Body</body></html>");
        await using var spool = new HybridSpoolStream();
        await spool.WriteAsync(payload);
        spool.Rewind();

        using var content = RewindingStreamContent.Create(spool, "text/html");

        await using var attempt1 = new MemoryStream();
        await content.CopyToAsync(attempt1);
        Assert.Equal(payload.Length, attempt1.Length);

        await using var attempt2 = new MemoryStream();
        await content.CopyToAsync(attempt2);
        Assert.Equal(payload.Length, attempt2.Length);
        Assert.Equal(Encoding.UTF8.GetString(payload), Encoding.UTF8.GetString(attempt2.GetBuffer(), 0, (int)attempt2.Length));
    }

    [Fact]
    public async Task DocumentJobWorker_Should_Not_Leak_Semaphore_Permits_When_Claim_Throws_Repeatedly()
    {
        var faultCount = 0;
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = Substitute.For<IDocumentJobQueue>();
        queue.TryClaimNextAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                if (Interlocked.Increment(ref faultCount) <= 4)
                {
                    throw new InvalidOperationException("Simulated transient PG failure.");
                }

                completed.TrySetResult();
                return Task.FromResult<ClaimedJob?>(null);
            });

        var services = new ServiceCollection();
        services.AddScoped(_ => queue);
        await using var sp = services.BuildServiceProvider();

        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero));
        using var worker = new DocumentJobWorker(
            sp.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new WorkerOptions { MaxConcurrentJobs = 2, LeaseDurationSeconds = 60 }),
            fakeTime,
            NullLogger<DocumentJobWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        for (var i = 0; i < 6 && !completed.Task.IsCompleted; i++)
        {
            await Task.Delay(25);
            fakeTime.Advance(TimeSpan.FromSeconds(3));
        }

        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);

        Assert.True(faultCount >= 5);
        Assert.Equal(2, worker.AvailablePermits);
    }

    [Fact]
    public async Task DownloadDocumentJobArchive_Should_Compute_NonEmpty_Sha256Hex_And_Rewind_Stream()
    {
        var jobId = Guid.CreateVersion7();
        var zipBytes = "PK-fake-zip-bytes-for-sha256-check"u8.ToArray();
        var expectedSha256 = Convert.ToHexStringLower(SHA256.HashData(zipBytes));

        var readModel = Substitute.For<IDocumentJobReadModel>();
        readModel.FindByIdAsync(jobId, Arg.Any<CancellationToken>())
            .Returns(new DocumentJobDetailDto
            {
                Id = jobId,
                TemplateId = Guid.CreateVersion7(),
                TemplateVersionNumber = 1,
                OutputFormat = "Pdf",
                Status = "Succeeded",
                TotalCount = 1,
                SucceededCount = 1,
                FailedCount = 0,
                BundleAsZip = true,
                HasArchive = true,
                CancelRequested = false,
                AttemptCount = 1,
                Items = [],
                Version = 2,
                CreatedAt = DateTimeOffset.UnixEpoch,
                UpdatedAt = DateTimeOffset.UnixEpoch,
            });
        readModel.FindArchiveStorageKeyAsync(jobId, Arg.Any<CancellationToken>())
            .Returns("tenants/t/jobs/j/archive.zip");

        var storage = Substitute.For<IStoragePort>();
        storage.DownloadAsync("tenants/t/jobs/j/archive.zip", Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(zipBytes));

        var handler = new DownloadDocumentJobArchiveQueryHandler(readModel, storage);
        var result = await handler.Handle(new DownloadDocumentJobArchiveQuery(jobId), CancellationToken.None);

        Assert.Equal(expectedSha256, result.Sha256Hex);
        Assert.Equal(zipBytes.Length, result.FileSizeBytes);
        Assert.Equal(0, result.Content.Position);
        await result.Content.DisposeAsync();
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request, cancellationToken);
    }
}
