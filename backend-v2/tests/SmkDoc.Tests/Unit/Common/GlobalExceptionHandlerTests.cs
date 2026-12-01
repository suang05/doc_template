using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using SmkDoc.Api.Middleware;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class GlobalExceptionHandlerTests
{
    [Fact]
    public async Task TryHandleAsync_DomainValidationException_WritesRfc9457JsonWithErrors()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var context = new DefaultHttpContext
        {
            Request = { Path = "/api/v1/templates" },
            Response = { Body = new MemoryStream() },
        };

        var handled = await handler.TryHandleAsync(
            context,
            DomainValidationException.InvalidFormat("slug", "BAD SLUG"),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(422, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType, StringComparison.Ordinal);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        var root = doc.RootElement;
        Assert.Equal(ErrorCodes.ValidationFailed, root.GetProperty("errorCode").GetString());
        Assert.Equal("/api/v1/templates", root.GetProperty("instance").GetString());
        Assert.Equal("/slug", root.GetProperty("errors")[0].GetProperty("pointer").GetString());
    }

    [Fact]
    public async Task TryHandleAsync_IdempotencyInProgress_SetsRetryAfterHeader()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };

        await handler.TryHandleAsync(context, ConflictException.IdempotencyInProgress("idem-1"), CancellationToken.None);

        Assert.Equal(409, context.Response.StatusCode);
        Assert.Equal("2", context.Response.Headers.RetryAfter.ToString());
    }
}
