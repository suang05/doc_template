namespace SmkDoc.Application.Common.Interfaces;

public interface ITokenIssuer
{
    IssuedAccessToken IssueAccessToken(UserTokenSubject subject);

    GeneratedRefreshToken GenerateRefreshToken();

    string HashRefreshToken(string rawToken);
}
