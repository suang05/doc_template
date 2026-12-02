namespace SmkDoc.Infrastructure.Configuration;

public sealed class SmtpOptions
{
    public const string SectionName = "Notifications:Smtp";

    public bool Enabled { get; init; }

    public string Host { get; init; } = string.Empty;

    public int Port { get; init; } = 587;

    public string Username { get; init; } = string.Empty;

    public string Password { get; init; } = string.Empty;

    public string FromAddress { get; init; } = string.Empty;
}
