using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.Notifications;

public enum NotificationSeverity { Info, Warning, Critical }

/// <summary>An alert for one member, shown in the application.</summary>
[Table("notifications")]
public sealed class Notification : TenantEntity
{
    public required Guid UserId { get; init; }

    /// <summary>The alert it belongs to. A member gets each alert once, however often its message arrives.</summary>
    public required Guid AlertId { get; init; }

    /// <summary>Such as integrity.changes. The web application has the text for it.</summary>
    [MaxLength(50)]
    public required string Kind { get; init; }
    public required NotificationSeverity Severity { get; init; }

    /// <summary>JSON object with IDs and numbers.</summary>
    public required string Data { get; init; }
    public bool Emailed { get; init; }
    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>What a member chose. Without a row, members who can approve baselines get alerts and others do not.</summary>
[Table("notification_preferences")]
public sealed class NotificationPreference : TenantEntity
{
    public required Guid UserId { get; init; }
    public bool InApp { get; set; }
    public bool Email { get; set; }
}
