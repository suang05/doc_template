using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class SmtpOptionsValidator : IValidateOptions<SmtpOptions>
{
    private static readonly EmailAddressAttribute EmailValidator = new();

    public ValidateOptionsResult Validate(string? name, SmtpOptions options)
    {
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.Host))
        {
            failures.Add("Notifications:Smtp:Host is required when SMTP is enabled.");
        }

        if (options.Port is < 1 or > 65535)
        {
            failures.Add("Notifications:Smtp:Port must be between 1 and 65535.");
        }

        if (string.IsNullOrWhiteSpace(options.FromAddress) || !EmailValidator.IsValid(options.FromAddress))
        {
            failures.Add("Notifications:Smtp:FromAddress must be a valid email address when SMTP is enabled.");
        }

        if (string.IsNullOrWhiteSpace(options.Username))
        {
            failures.Add("Notifications:Smtp:Username is required when SMTP is enabled.");
        }

        if (string.IsNullOrWhiteSpace(options.Password))
        {
            failures.Add("Notifications:Smtp:Password is required when SMTP is enabled.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}
