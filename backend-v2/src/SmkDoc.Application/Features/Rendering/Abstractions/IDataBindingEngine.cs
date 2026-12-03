namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IDataBindingEngine
{
    Task<BoundDataContext> BindAsync(DataBindingInput input, CancellationToken ct);
}
