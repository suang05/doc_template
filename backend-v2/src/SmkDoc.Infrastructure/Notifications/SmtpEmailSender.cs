using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Notifications;

public sealed class SmtpEmailSender(
    IOptions<SmtpOptions> options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    private const int TimeoutMs = 10_000;

    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var cfg = options.Value;
        if (!cfg.Enabled)
        {
            NotificationLogEvents.SmtpDisabledSkipped(logger, message.Subject);
            return;
        }

        using var mail = new MailMessage(cfg.FromAddress, message.ToAddress, message.Subject, message.HtmlBody)
        {
            IsBodyHtml = true,
        };

        using var client = new SmtpClient(cfg.Host, cfg.Port)
        {
            EnableSsl = true,
            Timeout = TimeoutMs,
            Credentials = new NetworkCredential(cfg.Username, cfg.Password),
        };

        try
        {
            await client.SendMailAsync(mail, ct);
            NotificationLogEvents.EmailSent(logger, message.Subject);
        }
        catch (SmtpException ex)
        {
            NotificationLogEvents.EmailDeliveryFailed(logger, message.Subject, ex);
            throw new ExternalServiceException("Transactional email delivery failed.", ex);
        }
    }
}
