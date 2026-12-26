using System.Net;
using System.Net.Sockets;
using System.Text;
using Core.Entities;
using Core.Interfaces;
using Infrastructure.Helpers;
using Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace API.Tests;

public sealed class EmailTests : IDisposable
{
    private readonly StoreFixture _store = new();
    private readonly IEmailTransport _transport = Substitute.For<IEmailTransport>();

    public EmailTests() => _transport.IsConfigured.Returns(true);

    public void Dispose() => _store.Dispose();

    private static OutboxEmail NewEmail() => new() { To = "a@test.com", Subject = "Hello", HtmlBody = "<p>secret link</p>" };

    private async Task Queue(OutboxEmail email)
    {
        await using var db = _store.Db();
        db.OutboxEmails.Add(email);
        await db.SaveChangesAsync();
    }

    private async Task Process()
    {
        await using var db = _store.Db();
        await new EmailOutboxProcessor(db, _transport, NullLogger<EmailOutboxProcessor>.Instance).ProcessAsync();
    }

    [Fact]
    public async Task Email_is_sent_once_and_its_text_removed()
    {
        await Queue(NewEmail());
        await Process();
        await Process();

        await _transport.Received(1).SendAsync(Arg.Any<OutboxEmail>(), Arg.Any<CancellationToken>());
        var email = Assert.Single(await _store.Outbox());
        Assert.NotNull(email.SentAt);
        Assert.Empty(email.HtmlBody);
    }

    [Fact]
    public async Task Failed_email_is_kept_and_retried_later()
    {
        _transport.SendAsync(default!, default).ThrowsAsyncForAnyArgs(new IOException("mail server down"));
        await Queue(NewEmail());
        await Process();
        await Process(); // not due yet

        var email = Assert.Single(await _store.Outbox());
        Assert.Equal((1, "mail server down"), (email.Attempts, email.LastError));
        Assert.Null(email.SentAt);
        Assert.True(email.NextAttemptAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task Outdated_email_is_not_sent()
    {
        var email = NewEmail();
        email.CreatedAt = DateTime.UtcNow.AddDays(-2);
        await Queue(email);
        await Process();

        await _transport.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task Smtp_transport_talks_to_a_mail_server()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = RunMailServer(listener);

        await new SmtpEmailTransport(Options.Create(new EmailSettings
        {
            SmtpHost = "127.0.0.1", SmtpPort = ((IPEndPoint)listener.LocalEndpoint).Port, From = "shop@test.com"
        })).SendAsync(NewEmail(), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20));

        var received = await server.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("RCPT TO:<a@test.com>", received, StringComparison.Ordinal);
        Assert.Contains("Subject: Hello", received, StringComparison.Ordinal);
        Assert.Contains("secret link", received, StringComparison.Ordinal);
    }

    private static async Task<string> RunMailServer(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync();
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true, NewLine = "\r\n" };
        var received = new StringBuilder();
        var inMessage = false;

        await writer.WriteLineAsync("220 test");

        while (await reader.ReadLineAsync() is { } line)
        {
            received.AppendLine(line);

            if (inMessage)
            {
                if (line != ".") continue;
                inMessage = false;
                await writer.WriteLineAsync("250 ok");
            }
            else if (line == "DATA")
            {
                inMessage = true;
                await writer.WriteLineAsync("354 go");
            }
            else if (line == "QUIT")
            {
                await writer.WriteLineAsync("221 bye");
                break;
            }
            else await writer.WriteLineAsync("250 ok");
        }

        return received.ToString();
    }
}
