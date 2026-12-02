namespace SmkDoc.Application.Common.Interfaces;

public sealed record UserTokenSubject(Guid UserId, string Email, string DisplayName, string SystemRole);
