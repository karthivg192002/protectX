using System.Text.Json;
using MailKit.Net.Smtp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;

namespace protectZ.application.Common.Email;

/// <summary>An email to send. The content is encrypted, because it has an address and often a link that signs someone in.</summary>
public sealed record EmailRequested(string Content) : MessageData
{
    public const string Type = "email.requested.v1";
    public override string MessageType => Type;
}

/// <summary>Emails are sent through the outbox: they are not lost, and a slow mail server does not delay a response.</summary>
public interface IEmailComposer
{
    /// <param name="recipient">Address.</param>
    /// <param name="subject">Subject.</param>
    /// <param name="text">Plain text.</param>
    /// <param name="expiresAt">When the link in the text stops working. Later the email is not sent any more.</param>
    /// <returns>A message to save in the transaction of the change that causes the email.</returns>
    EmailRequested Compose(string recipient, string subject, string text, DateTimeOffset? expiresAt = null);
}

internal sealed record EmailContent(string Recipient, string Subject, string Text, DateTimeOffset? ExpiresAt)
{
    public const string Purpose = "protectZ.email.v1";
}

public sealed class EmailComposer(IDataProtectionProvider protection) : IEmailComposer
{
    public EmailRequested Compose(string recipient, string subject, string text, DateTimeOffset? expiresAt = null) =>
        new(protection.CreateProtector(EmailContent.Purpose).Protect(JsonSerializer.Serialize(new EmailContent(recipient, subject, text, expiresAt))));
}

/// <summary>Sends the emails. After a crash at the wrong moment an email can arrive twice, but it is not lost.</summary>
public sealed partial class EmailDelivery(IDataProtectionProvider protection, IEmailSender sender, TimeProvider time, ILogger<EmailDelivery> logger)
    : MessageHandler
{
    public const string Consumer = "email.send";

    public override async Task HandleAsync(Envelope message, ProtectZDbContext db, CancellationToken ct)
    {
        var json = protection.CreateProtector(EmailContent.Purpose).Unprotect(message.Read<EmailRequested>().Content);
        var email = JsonSerializer.Deserialize<EmailContent>(json)!;
        if (email.ExpiresAt <= time.GetUtcNow())
        {
            LogExpired(message.MessageId);
            return;
        }
        try { await sender.SendAsync(email.Recipient, email.Subject, email.Text, ct); }
        catch (SmtpCommandException e) when (e.ErrorCode == SmtpErrorCode.RecipientNotAccepted && (int)e.StatusCode >= 500)
        {
            // Anyone can enter an address that does not exist. That is no fault, and trying again does not help.
            LogRefused(message.MessageId, (int)e.StatusCode);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Email {MessageId} was not sent, because its link has expired")]
    private partial void LogExpired(Guid messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server refused the recipient of email {MessageId} with status {Status}")]
    private partial void LogRefused(Guid messageId, int status);
}
