using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Common.Idempotency;

/// <summary>
/// A request that a client sent with an Idempotency-Key header. It is saved in the transaction of the change it made,
/// together with the result, so a repeated request gets the same result and changes nothing.
/// Keys belong to one user in one organization, so users cannot see or block each other's results.
/// </summary>
[Table("idempotency_keys")]
public sealed class IdempotencyKey : ITenantOwned
{
    public required Guid OrganizationId { get; init; }
    public required Guid UserId { get; init; }

    /// <summary>Method and path, such as POST /api/v1/organizations/{id}/invitations with the ID filled in.</summary>
    public required string Route { get; init; }

    /// <summary>As the client sent it.</summary>
    public required string Key { get; init; }

    /// <summary>Of route and body. The same key with another request is refused.</summary>
    public required byte[] RequestSha256 { get; init; }

    /// <summary>The result of the work as JSON. Null only while the first request is still running.</summary>
    public string? Response { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>After this the key can be used again.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }
}
