using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Api.Filters;

public sealed class ETagResponseFilter : IAsyncResultFilter
{
    public Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ObjectResult { Value: not null } objectResult
            && TryExtractVersion(objectResult.Value, out var version))
        {
            context.HttpContext.Response.Headers.ETag =
                string.Create(CultureInfo.InvariantCulture, $"\"v{version}\"");
        }

        return next();
    }

    private static bool TryExtractVersion(object value, out long version)
    {
        if (value is IVersionedDto direct)
        {
            version = direct.Version;
            return true;
        }

        var type = value.GetType();
        if (type.IsGenericType && type.Name.StartsWith("ApiResponse`", StringComparison.Ordinal))
        {
            var data = type.GetProperty("Data")?.GetValue(value);
            if (data is IVersionedDto wrapped)
            {
                version = wrapped.Version;
                return true;
            }
        }

        version = 0;
        return false;
    }
}
