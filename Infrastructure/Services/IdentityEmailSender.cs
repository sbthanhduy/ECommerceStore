using Core.Entities;
using Core.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Services;

/// <summary>
/// Used by the built-in Identity endpoints, which already HTML encode what they pass in. They keep one sender for
/// all requests, so every email needs its own database connection.
/// </summary>
public class IdentityEmailSender(IServiceScopeFactory scopeFactory, StoreEmails emails) : IEmailSender<AppUser>
{
    public Task SendConfirmationLinkAsync(AppUser user, string email, string confirmationLink) =>
        QueueAsync(new OutboxEmail
        {
            To = email,
            Subject = "Confirm your email address",
            HtmlBody = $"<p>Please <a href=\"{confirmationLink}\">confirm your email address</a>.</p>"
        });

    public Task SendPasswordResetLinkAsync(AppUser user, string email, string resetLink) =>
        QueueAsync(new OutboxEmail
        {
            To = email,
            Subject = "Reset your password",
            HtmlBody = $"<p>You can <a href=\"{resetLink}\">choose a new password</a>.</p>"
        });

    public Task SendPasswordResetCodeAsync(AppUser user, string email, string resetCode) =>
        QueueAsync(emails.ResetPassword(email, resetCode));

    private async Task QueueAsync(OutboxEmail email)
    {
        using var scope = scopeFactory.CreateScope();
        var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        unit.Repository<OutboxEmail>().Add(email);
        await unit.Complete();
    }
}
