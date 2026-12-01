using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SmkDoc.Application.Common.Exceptions;

namespace SmkDoc.Api.Binders;

public sealed class IfMatchVersionModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var headers = bindingContext.HttpContext.Request.Headers;
        if (!headers.TryGetValue("If-Match", out var values) || values.Count == 0)
        {
            throw PreconditionRequiredException.MissingIfMatch();
        }

        var raw = values[0]?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            throw PreconditionRequiredException.MissingIfMatch();
        }

        if (!TryParseStrongVersionTag(raw, out var version))
        {
            throw PreconditionFailedException.InvalidIfMatchHeader();
        }

        bindingContext.Result = ModelBindingResult.Success(version);
        return Task.CompletedTask;
    }

    internal static bool TryParseStrongVersionTag(string raw, out long version)
    {
        version = 0;
        if (raw.Length < 4 || raw[0] != '"' || raw[^1] != '"' || raw[1] != 'v')
        {
            return false;
        }

        var numberSpan = raw.AsSpan(2, raw.Length - 3);
        return long.TryParse(numberSpan, NumberStyles.None, CultureInfo.InvariantCulture, out version)
            && version > 0;
    }
}
