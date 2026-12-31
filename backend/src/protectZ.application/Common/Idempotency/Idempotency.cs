using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using protectZ.application.Common.Persistence;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Common.Idempotency;

namespace protectZ.application.Common.Idempotency;

/// <summary>What the API read from a request with an Idempotency-Key header.</summary>
/// <param name="Key">As the client sent it.</param>
/// <param name="Route">Method and path.</param>
/// <param name="RequestSha256">Of route and body.</param>
public sealed record IdempotentRequest(string Key, string Route, byte[] RequestSha256);

/// <summary>
/// One per HTTP request. The API sets <see cref="Request"/>; the first organization session of the request takes it, so
/// the key is stored in the transaction of the change, after the permission check.
/// </summary>
public sealed class IdempotencyContext
{
    public IdempotentRequest? Request { get; set; }

    /// <summary>True once an organization session has taken the request.</summary>
    public bool Used { get; private set; }

    /// <summary>True if the result is that of an earlier request with the same key.</summary>
    public bool Replayed { get; internal set; }

    internal IdempotentRequest? Take()
    {
        if (Request is null || Used) return null;
        Used = true;
        return Request;
    }
}

internal static class IdempotencyStore
{
    /// <summary>How long a key protects against repetition. Clients retry within minutes.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    /// <summary>
    /// Claims the key for this transaction, or returns the result of the earlier request with the key. A request with the
    /// same key that is still running holds the row, so this waits until it commits or rolls back.
    /// </summary>
    /// <exception cref="ConflictException">The key was used for a different request.</exception>
    public static async Task<string?> ClaimAsync(
        this ProtectZDbContext db, Guid organizationId, Guid userId, IdempotentRequest request, DateTimeOffset now, CancellationToken ct)
    {
        // Row-level security limits this to the organization of the session. Expired keys can be used again.
        await db.Set<IdempotencyKey>().Where(k => k.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        var expires = now + Lifetime;
        var claimed = await db.Database.ExecuteSqlAsync($"""
            insert into idempotency_keys (organization_id, user_id, route, key, request_sha256, created_at, expires_at)
            values ({organizationId}, {userId}, {request.Route}, {request.Key}, {request.RequestSha256}, {now}, {expires})
            on conflict do nothing
            """, ct);
        if (claimed == 1) return null;

        var earlier = await Find(db, userId, request).Select(k => new { k.RequestSha256, k.Response }).SingleAsync(ct);
        if (!earlier.RequestSha256.AsSpan().SequenceEqual(request.RequestSha256))
            throw new ConflictException("This Idempotency-Key was used for a different request. Send a new key.", "idempotency_key_reused");
        return earlier.Response
            ?? throw new ConflictException("A request with this Idempotency-Key is still running. Try again shortly.", "idempotency_in_progress");
    }

    public static Task SaveResultAsync<T>(this ProtectZDbContext db, Guid userId, IdempotentRequest request, T result, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(result, Json);
        return Find(db, userId, request).ExecuteUpdateAsync(s => s.SetProperty(k => k.Response, json), ct);
    }

    public static T Restore<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Json) ?? throw new InvalidOperationException("A stored result is empty.");

    private static IQueryable<IdempotencyKey> Find(ProtectZDbContext db, Guid userId, IdempotentRequest request) =>
        db.Set<IdempotencyKey>().Where(k => k.UserId == userId && k.Route == request.Route && k.Key == request.Key);
}

internal sealed class IdempotencyKeyConfiguration : IEntityTypeConfiguration<IdempotencyKey>
{
    public void Configure(EntityTypeBuilder<IdempotencyKey> builder)
    {
        builder.HasKey(k => new { k.OrganizationId, k.UserId, k.Route, k.Key });
        builder.Property(k => k.Route).HasMaxLength(300);
        builder.Property(k => k.Key).HasMaxLength(255);
        builder.Property(k => k.Response).HasColumnType("jsonb");
        builder.HasIndex(k => new { k.OrganizationId, k.ExpiresAt });
    }
}
