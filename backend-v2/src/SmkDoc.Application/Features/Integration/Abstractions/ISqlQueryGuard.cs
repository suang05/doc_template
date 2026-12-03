namespace SmkDoc.Application.Features.Integration.Abstractions;

public interface ISqlQueryGuard
{
    void EnsureReadOnlySelect(string sql);
}
