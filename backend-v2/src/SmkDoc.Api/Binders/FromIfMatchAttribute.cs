using Microsoft.AspNetCore.Mvc;

namespace SmkDoc.Api.Binders;

[AttributeUsage(AttributeTargets.Parameter)]
public sealed class FromIfMatchAttribute : ModelBinderAttribute
{
    public FromIfMatchAttribute()
        : base(typeof(IfMatchVersionModelBinder))
    {
    }
}
