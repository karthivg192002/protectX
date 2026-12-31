using System.Text.Json;
using protectZ.application.Common.Security;
using protectZ.domain.Common.Audit;

namespace protectZ.application.Common.Audit;

public static class AuditTrail
{
    /// <summary>
    /// Creates an entry for something the user did. Save it in the transaction of the change, as its last step: from then
    /// on other audited changes of the organization wait for the commit. In an organization session use the Audit method
    /// of the scope, which does this.
    /// </summary>
    /// <param name="actor">Signed-in user.</param>
    /// <param name="organizationId">Organization in which it happened.</param>
    /// <param name="action">Such as member.removed.</param>
    /// <param name="targetType">What kind of ID <paramref name="targetId"/> is.</param>
    /// <param name="targetId">What was changed.</param>
    /// <param name="data">Details, written as a JSON object. No names, email addresses or secrets: entries cannot be erased.</param>
    public static AuditLog Entry(this Actor actor, Guid organizationId, string action, string targetType, Guid targetId, object data) => new()
    {
        OrganizationId = organizationId,
        ActorType = AuditActorType.User,
        ActorId = actor.UserId,
        Action = action,
        TargetType = targetType,
        TargetId = targetId,
        CorrelationId = actor.CorrelationId,
        Data = JsonSerializer.Serialize(data),
    };
}
