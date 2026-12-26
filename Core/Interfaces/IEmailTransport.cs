using Core.Entities;

namespace Core.Interfaces;

public interface IEmailTransport
{
    bool IsConfigured { get; }
    Task SendAsync(OutboxEmail email, CancellationToken token);
}
