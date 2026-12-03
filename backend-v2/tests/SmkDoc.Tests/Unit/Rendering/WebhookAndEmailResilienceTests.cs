using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Notifications;
using SmkDoc.Infrastructure.Rendering;
using SmkDoc.Infrastructure.Security;
using SmkDoc.Infrastructure.Storage;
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

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request, cancellationToken);
    }
}
