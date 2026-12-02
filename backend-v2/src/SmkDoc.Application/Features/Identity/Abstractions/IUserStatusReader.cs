namespace SmkDoc.Application.Features.Identity.Abstractions;

public interface IUserStatusReader
{
    Task<UserStatusRecord?> GetStatusAsync(Guid userId, CancellationToken ct);

    Task InvalidateAsync(Guid userId, CancellationToken ct);
}
