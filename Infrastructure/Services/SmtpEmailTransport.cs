using Core.Entities;
using Core.Interfaces;
using Infrastructure.Helpers;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Infrastructure.Services;

public class SmtpEmailTransport(IOptions<EmailSettings> options) : IEmailTransport
{
    private readonly EmailSettings _settings = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_settings.SmtpHost);

    public async Task SendAsync(OutboxEmail email, CancellationToken token)
    {
        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_settings.StoreName, _settings.From));
        message.To.Add(MailboxAddress.Parse(email.To));
        message.Subject = email.Subject;
        message.Body = new BodyBuilder { HtmlBody = email.HtmlBody }.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(_settings.SmtpHost, _settings.SmtpPort, GetSecurity(), token);

        if (!string.IsNullOrEmpty(_settings.Username))
        {
            await client.AuthenticateAsync(_settings.Username, _settings.Password ?? "", token);
        }

        await client.SendAsync(new SendRequest(message), token);
        await client.DisconnectAsync(true, token);
    }

    private SecureSocketOptions GetSecurity()
    {
        if (_settings.SmtpPort == 465) return SecureSocketOptions.SslOnConnect;

        // Never send a password over an unencrypted connection
        return string.IsNullOrEmpty(_settings.Username)
            ? SecureSocketOptions.StartTlsWhenAvailable
            : SecureSocketOptions.StartTls;
    }
}
