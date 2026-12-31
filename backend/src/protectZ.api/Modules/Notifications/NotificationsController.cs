using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.Notifications;
using protectZ.domain.Modules.Notifications;

namespace protectZ.api.Modules.Notifications;

/// <summary>The caller's own alerts in an organization.</summary>
[ApiController]
[Route("api/v1/notifications")]
public sealed class NotificationsController(INotificationService notifications) : ControllerBase
{
    [HttpGet]
    public async Task<Page<NotificationResponse>> List([OrganizationHeader] Guid organizationId, bool? unread, int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        return (await notifications.ListAsync(organizationId, HttpContext.Actor(), unread == true, size, after, ct)).Map(NotificationResponse.From);
    }

    [HttpGet("unread-count")]
    public Task<UnreadCount> Unread([OrganizationHeader] Guid organizationId, CancellationToken ct) =>
        notifications.CountUnreadAsync(organizationId, HttpContext.Actor(), ct);

    /// <summary>Marks one alert as read, or all without an ID.</summary>
    [HttpPost("read")]
    public Task<UnreadCount> Read([OrganizationHeader] Guid organizationId, MarkReadRequest request, CancellationToken ct) =>
        notifications.MarkReadAsync(organizationId, HttpContext.Actor(), request.Id, ct);

    [HttpGet("preferences")]
    public Task<AlertPreferences> Preferences([OrganizationHeader] Guid organizationId, CancellationToken ct) =>
        notifications.PreferencesAsync(organizationId, HttpContext.Actor(), ct);

    [HttpPut("preferences")]
    public Task<AlertPreferences> SetPreferences([OrganizationHeader] Guid organizationId, AlertPreferences request, CancellationToken ct) =>
        notifications.SetPreferencesAsync(organizationId, HttpContext.Actor(), request, ct);
}

public sealed record MarkReadRequest(Guid? Id);

/// <param name="Kind">integrity.changes, agent.silent or agent.signalled.</param>
/// <param name="Data">IDs and numbers; they depend on the kind.</param>
public sealed record NotificationResponse(Guid Id, string Kind, string Severity, JsonElement Data, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt)
{
    public static NotificationResponse From(Notification n) =>
        new(n.Id, n.Kind, EnumText.ToText(n.Severity), JsonElement.Parse(n.Data), n.CreatedAt, n.ReadAt);
}
