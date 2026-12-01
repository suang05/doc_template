using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using SmkDoc.Api.Binders;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Filters;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Models;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class IfMatchAndETagTests
{
    [Theory]
    [InlineData("\"v1\"", 1)]
    [InlineData("\"v42\"", 42)]
    public async Task BindModelAsync_ValidStrongVersionTag_BindsLongVersion(string header, long expected)
    {
        var binder = new IfMatchVersionModelBinder();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.IfMatch = header;

        var bindingContext = new DefaultModelBindingContext
        {
            ActionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor()),
        };

        await binder.BindModelAsync(bindingContext);

        Assert.True(bindingContext.Result.IsModelSet);
        Assert.Equal(expected, bindingContext.Result.Model);
    }

    [Fact]
    public async Task BindModelAsync_MissingIfMatchHeader_Throws428PreconditionRequired()
    {
        var binder = new IfMatchVersionModelBinder();
        var bindingContext = new DefaultModelBindingContext
        {
            ActionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()),
        };

        await Assert.ThrowsAsync<PreconditionRequiredException>(() => binder.BindModelAsync(bindingContext));
    }

    [Theory]
    [InlineData("W/\"v1\"")]
    [InlineData("v1")]
    [InlineData("\"v0\"")]
    [InlineData("\"abc\"")]
    public async Task BindModelAsync_InvalidIfMatchFormat_Throws412PreconditionFailed(string header)
    {
        var binder = new IfMatchVersionModelBinder();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.IfMatch = header;

        var bindingContext = new DefaultModelBindingContext
        {
            ActionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor()),
        };

        await Assert.ThrowsAsync<PreconditionFailedException>(() => binder.BindModelAsync(bindingContext));
    }

    [Fact]
    public async Task OnResultExecutionAsync_WrappedVersionedDto_EmitsQuotedETagHeader()
    {
        var filter = new ETagResponseFilter();
        var httpContext = new DefaultHttpContext();
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var result = new OkObjectResult(new ApiResponse<VersionedSampleDto>(new VersionedSampleDto(7)));
        var executingContext = new ResultExecutingContext(actionContext, [], result, new object());
        var executedContext = new ResultExecutedContext(actionContext, [], result, new object());

        await filter.OnResultExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.Equal("\"v7\"", httpContext.Response.Headers.ETag.ToString());
    }

    private sealed record VersionedSampleDto(long Version) : IVersionedDto;
}
