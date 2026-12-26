using API.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace API.SignalR;

[Authorize]
public class NotificationHub : Hub
{
    // A group per user reaches every open tab and device. SignalR removes closed connections itself.
    public static string GroupFor(string email) => $"user:{email.ToUpperInvariant()}";

    public override async Task OnConnectedAsync()
    {
        var email = Context.User?.GetEmail();

        if (!string.IsNullOrEmpty(email))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(email));
        }

        await base.OnConnectedAsync();
    }
}
