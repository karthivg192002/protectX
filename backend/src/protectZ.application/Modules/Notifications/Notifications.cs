using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Options;
using protectZ.application.Common;
using protectZ.application.Common.Email;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.FileIntegrity.Contracts;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Modules.Notifications;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.Notifications;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.HasEnumText(n => n.Severity);
        builder.Property(n => n.Data).HasColumnType("jsonb");
        builder.HasIndex(n => new { n.OrganizationId, n.UserId, n.AlertId }).IsUnique();
        builder.HasIndex(n => new { n.OrganizationId, n.UserId, n.CreatedAt, n.Id });
    }
}

internal sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder) => builder.HasIndex(p => new { p.OrganizationId, p.UserId }).IsUnique();
}

/// <summary>
/// Makes one alert of a message and gives it to the members who want it, in the application and by email. The email has
/// numbers and a link only: a path can hold personal data, and mailboxes are outside our protection.
/// </summary>
public sealed class AlertSender(
    IMemberDirectory members, IUserDirectory users, IEmailComposer emails, IOptions<WebAppOptions> webApp, TimeProvider time) : MessageHandler
{
    public const string Consumer = "notifications.alerts";
    public const int MaxEmailsPerHour = 10;

    private sealed record Alert(Guid Id, string Kind, NotificationSeverity Severity, object Data, string Subject, string Text);

    public override async Task HandleAsync(Envelope message, ProtectZDbContext db, CancellationToken ct)
    {
        var alert = Read(message);
        var organizationId = message.OrganizationId!.Value;
        var preferences = await db.Set<NotificationPreference>().ToDictionaryAsync(p => p.UserId, ct);
        var recipients = (await members.ListActiveAsync(db, ct))
            // Someone who switched alerts on and has since lost the right to see assets gets none.
            .Where(m => m.Permissions.Contains(P.AssetRead))
            .Select(m => (m.UserId, Choice: preferences.TryGetValue(m.UserId, out var own) ? (own.InApp, own.Email) : NotificationService.Default(m.Permissions)))
            .Where(r => r.Choice.InApp || r.Choice.Email).ToList();
        if (recipients.Count == 0) return;

        var ids = recipients.Select(r => r.UserId).ToList();
        var since = time.GetUtcNow().AddHours(-1);
        var mailed = await db.Set<Notification>().Where(n => ids.Contains(n.UserId) && n.Emailed && n.CreatedAt > since)
            .GroupBy(n => n.UserId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var profiles = await users.GetAsync(ids, ct);
        foreach (var (userId, choice) in recipients)
        {
            var sent = mailed.GetValueOrDefault(userId);
            var email = choice.Email && sent < MaxEmailsPerHour && profiles.ContainsKey(userId);
            db.Add(new Notification
            {
                OrganizationId = organizationId, UserId = userId, AlertId = alert.Id, Kind = alert.Kind, Severity = alert.Severity,
                Data = JsonSerializer.Serialize(alert.Data, JsonSerializerOptions.Web), Emailed = email,
                // Kept as read for someone who wants emails only: it is needed for the limit.
                ReadAt = choice.InApp ? null : time.GetUtcNow(),
            });
            if (!email) continue;
            var last = sent + 1 == MaxEmailsPerHour ? "\n\nFor the next hour, further alerts are shown in protectZ only." : "";
            db.AddMessage(organizationId, message.CorrelationId, emails.Compose(profiles[userId].Email, alert.Subject,
                $"{alert.Text}\n\nOpen protectZ: {webApp.Value.PageUrl("notifications")}{last}\n\nYou can switch these emails off on the same page."), message.MessageId);
        }
        await db.SaveChangesAsync(ct);
    }

    private static Alert Read(Envelope message)
    {
        switch ($"{message.Type}.v{message.Version}")
        {
            case ChangesDetected.Type:
                var c = message.Read<ChangesDetected>();
                var suspicious = c.Suspicious > 0;
                return new(c.AlertId, "integrity.changes", suspicious ? NotificationSeverity.Critical : NotificationSeverity.Warning,
                    new { c.AgentId, c.DirectoryId, c.Unexpected, c.Suspicious },
                    suspicious ? "Suspicious file changes on a server" : "Unexpected file changes on a server",
                    $"On a monitored server, files changed that nobody approved: {c.Unexpected} unexpected, {c.Suspicious} suspicious.");
            case AgentSilent.Type:
                var s = message.Read<AgentSilent>();
                return new(message.MessageId, "agent.silent", NotificationSeverity.Warning, new { s.AgentId, s.LastHeartbeatAt },
                    "A server stopped reporting", "The agent on a monitored server has not reported for 5 minutes. Until it returns, changes there are not noticed.");
            case AgentSignalled.Type:
                var g = message.Read<AgentSignalled>();
                return new(message.MessageId, "agent.signalled", NotificationSeverity.Warning, new { g.AgentId, g.Signal },
                    "Check the agent on a server", "The agent on a monitored server behaves in an unusual way. This can be harmless, such as a manual update, or a sign that someone tampered with it.");
            default: throw new JsonException($"No alert for {message.Type}.");
        }
    }
}

public sealed record AlertPreferences(bool InApp, bool Email);

public sealed record UnreadCount(int Unread);

/// <summary>A member's own alerts. There is no way to see those of others.</summary>
public interface INotificationService
{
    /// <summary>Newest first.</summary>
    Task<Page<Notification>> ListAsync(Guid organizationId, Actor actor, bool unreadOnly, int limit, Cursor? after, CancellationToken ct);

    Task<UnreadCount> CountUnreadAsync(Guid organizationId, Actor actor, CancellationToken ct);

    /// <param name="notificationId">One alert, or null for all.</param>
    Task<UnreadCount> MarkReadAsync(Guid organizationId, Actor actor, Guid? notificationId, CancellationToken ct);

    Task<AlertPreferences> PreferencesAsync(Guid organizationId, Actor actor, CancellationToken ct);

    Task<AlertPreferences> SetPreferencesAsync(Guid organizationId, Actor actor, AlertPreferences preferences, CancellationToken ct);
}

public sealed class NotificationService(IOrganizationSession organizations, IMemberDirectory members, TimeProvider time) : INotificationService
{
    /// <summary>Those who can act on an alert get it unless they switch it off.</summary>
    internal static (bool InApp, bool Email) Default(IReadOnlySet<string> permissions) =>
        permissions.Contains(P.BaselineApprove) ? (true, true) : (false, false);

    public Task<Page<Notification>> ListAsync(Guid organizationId, Actor actor, bool unreadOnly, int limit, Cursor? after, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, (scope, token) =>
            Own(scope).Where(n => !unreadOnly || n.ReadAt == null).ToPageAsync(after, limit, token), ct);

    public Task<UnreadCount> CountUnreadAsync(Guid organizationId, Actor actor, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, UnreadAsync, ct);

    public Task<UnreadCount> MarkReadAsync(Guid organizationId, Actor actor, Guid? notificationId, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            var now = time.GetUtcNow();
            await Own(scope).Where(n => n.ReadAt == null && (notificationId == null || n.Id == notificationId))
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), token);
            return await UnreadAsync(scope, token);
        }, ct);

    public Task<AlertPreferences> PreferencesAsync(Guid organizationId, Actor actor, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            if (await scope.Db.Set<NotificationPreference>().SingleOrDefaultAsync(p => p.UserId == actor.UserId, token) is { } own)
                return new AlertPreferences(own.InApp, own.Email);
            var permissions = (await members.ListActiveAsync(scope.Db, token)).Single(m => m.UserId == actor.UserId).Permissions;
            var (inApp, email) = Default(permissions);
            return new AlertPreferences(inApp, email);
        }, ct);

    public Task<AlertPreferences> SetPreferencesAsync(Guid organizationId, Actor actor, AlertPreferences preferences, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.AssetRead, async (scope, token) =>
        {
            await scope.Db.Database.ExecuteSqlAsync($"""
                INSERT INTO public.notification_preferences (id, organization_id, user_id, in_app, email)
                VALUES (uuidv7(), {organizationId}, {actor.UserId}, {preferences.InApp}, {preferences.Email})
                ON CONFLICT (organization_id, user_id) DO UPDATE SET in_app = excluded.in_app, email = excluded.email, updated_at = now()
                """, token);
            scope.Audit("notifications.preferences_changed", "user", actor.UserId, new { preferences.InApp, preferences.Email });
            return preferences;
        }, ct);

    private static IQueryable<Notification> Own(OrganizationScope scope) => scope.Db.Set<Notification>().Where(n => n.UserId == scope.Actor.UserId);

    private static async Task<UnreadCount> UnreadAsync(OrganizationScope scope, CancellationToken ct) =>
        new(await Own(scope).CountAsync(n => n.ReadAt == null, ct));
}
