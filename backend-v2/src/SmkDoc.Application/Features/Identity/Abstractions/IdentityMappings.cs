using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.Abstractions;

public static class IdentityMappings
{
    public static UserSummaryDto ToSummaryDto(this User user) =>
        new()
        {
            Id = user.Id.Value,
            Email = user.Email.Value,
            DisplayName = user.DisplayName,
            SystemRole = user.SystemRole.ToString(),
            IsActive = user.IsActive,
            Version = user.Version,
            CreatedAt = user.CreatedAt,
        };
}
