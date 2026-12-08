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
        };

        if (!string.IsNullOrWhiteSpace(cfg.Username))
        {
            client.Credentials = new NetworkCredential(cfg.Username, cfg.Password);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(TimeoutMs));

        try
        {
            await client.SendMailAsync(mail, timeoutCts.Token);
            NotificationLogEvents.EmailSent(logger, message.Subject);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            NotificationLogEvents.EmailDeliveryFailed(logger, message.Subject, ex);
            throw new TimeoutException("Transactional email delivery timed out.", ex);
        }
        catch (SmtpException ex)
        {
            NotificationLogEvents.EmailDeliveryFailed(logger, message.Subject, ex);
            throw new ExternalServiceException("Transactional email delivery failed.", ex);
        }
    }
}
