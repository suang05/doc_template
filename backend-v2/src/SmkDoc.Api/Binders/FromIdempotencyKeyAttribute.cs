using Microsoft.AspNetCore.Mvc;

namespace SmkDoc.Api.Binders;

[AttributeUsage(AttributeTargets.Parameter)]
public sealed class FromIdempotencyKeyAttribute : ModelBinderAttribute
{
    public FromIdempotencyKeyAttribute()
        : base(typeof(IdempotencyKeyModelBinder))
    {
    }
}
