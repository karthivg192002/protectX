using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace protectZ.application.Common.Email;

public sealed class EmailOptions
{
    public string From { get; set; } = "";
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;

    /// <summary>Turn off only for a local mail catcher.</summary>
    public bool RequireTls { get; set; } = true;
    public string? UserName { get; set; }
    public string? Password { get; set; }

    /// <summary>For development: writes .eml files here and sends nothing. Files contain live tokens.</summary>
    public string? PickupDirectory { get; set; }

    internal bool IsValid => MailboxAddress.TryParse(From, out _)
        && string.IsNullOrEmpty(SmtpHost) != string.IsNullOrEmpty(PickupDirectory);
}

public interface IEmailSender
{
    Task SendAsync(string recipient, string subject, string text, CancellationToken ct);
}

public sealed class EmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(string recipient, string subject, string text, CancellationToken ct)
    {
        var settings = options.Value;
        using var message = new MimeMessage { Subject = subject, Body = new TextPart("plain") { Text = text } };
        message.From.Add(MailboxAddress.Parse(settings.From));
        message.To.Add(new MailboxAddress(null, recipient));

        if (!string.IsNullOrEmpty(settings.PickupDirectory))
        {
            Directory.CreateDirectory(settings.PickupDirectory);
            await message.WriteToAsync(Path.Combine(settings.PickupDirectory, $"{Guid.CreateVersion7()}.eml"), ct);
            return;
        }

        using var smtp = new SmtpClient { Timeout = 10_000 };
        await smtp.ConnectAsync(settings.SmtpHost!, settings.SmtpPort,
            settings.RequireTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None, ct);
        if (!string.IsNullOrEmpty(settings.UserName)) await smtp.AuthenticateAsync(settings.UserName, settings.Password ?? "", ct);
        await smtp.SendAsync(message, ct);
        await smtp.DisconnectAsync(true, ct);
    }
}
