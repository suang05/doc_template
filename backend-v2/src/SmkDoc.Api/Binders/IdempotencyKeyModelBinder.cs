using Microsoft.AspNetCore.Mvc.ModelBinding;
using SmkDoc.Application.Common.Exceptions;

namespace SmkDoc.Api.Binders;

public sealed class IdempotencyKeyModelBinder : IModelBinder
{
    public const string HeaderName = "Idempotency-Key";

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var raw = bindingContext.HttpContext.Request.Headers[HeaderName].ToString().Trim();
        if (string.IsNullOrEmpty(raw) || raw.Length > 128 || !IsPrintableAscii(raw))
        {
            throw new BadRequestException(
                "A valid 'Idempotency-Key' header (1..128 printable ASCII characters) is required.");
        }

        bindingContext.Result = ModelBindingResult.Success(raw);
        return Task.CompletedTask;
    }

    private static bool IsPrintableAscii(string value) =>
        value.All(ch => ch is >= ' ' and <= '~');
}
