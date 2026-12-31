using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using protectZ.api.Common.Security;
using protectZ.application.Common.Security;
using protectZ.domain.Common.Exceptions;

namespace protectZ.api.Common.RateLimiting;

/// <summary>Requests per minute. The limit per client address is set in <see cref="ApiExtensions.AddApi"/>.</summary>
public sealed class RequestLimitOptions
{
    /// <summary>For each signed-in user, across all their organizations and addresses.</summary>
    public int PerUserPerMinute { get; set; } = 240;

    /// <summary>For all users of one organization together, counted after the membership check.</summary>
    public int PerOrganizationPerMinute { get; set; } = 1200;
}

/// <summary>
/// Limits per user and per organization. <see cref="SharedRateLimits"/> says where they are counted.
/// </summary>
public sealed class RequestLimits : IOrganizationRequestLimit, IDisposable
{
    private readonly PartitionedRateLimiter<Guid> _users;
    private readonly PartitionedRateLimiter<Guid> _organizations;

    public RequestLimits(IOptions<RequestLimitOptions> options, SharedRateLimits shared)
    {
        _users = PartitionedRateLimiter.Create<Guid, Guid>(id => shared.PerMinute("user", id, options.Value.PerUserPerMinute));
        _organizations = PartitionedRateLimiter.Create<Guid, Guid>(id => shared.PerMinute("organization", id, options.Value.PerOrganizationPerMinute));
    }

    public Task EnforceAsync(Guid organizationId, CancellationToken ct) => AcquireAsync(_organizations, organizationId,
        "Your organization has sent too many requests. Try again shortly.", ct);

    /// <exception cref="TooManyRequestsException">The user has used their quota.</exception>
    public Task EnforceUserAsync(Guid userId, CancellationToken ct) =>
        AcquireAsync(_users, userId, "You have sent too many requests. Try again shortly.", ct);

    /// <summary>Retry-After in whole seconds, at least one.</summary>
    public static string Seconds(TimeSpan wait) =>
        Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

    public void Dispose()
    {
        _users.Dispose();
        _organizations.Dispose();
    }

    private static async Task AcquireAsync(PartitionedRateLimiter<Guid> limiter, Guid key, string message, CancellationToken ct)
    {
        using var lease = await limiter.AcquireAsync(key, cancellationToken: ct);
        if (lease.IsAcquired) return;
        throw new TooManyRequestsException(message, retryAfter: lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? retry : null);
    }
}

/// <summary>
/// The limit per user. It runs after authentication, so the user is known, and after the limit per address, so a flood
/// of requests is stopped before tokens are checked. Endpoints with [DisableRateLimiting] are not counted.
/// </summary>
internal sealed class UserRateLimitMiddleware(RequestDelegate next, RequestLimits limits)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && context.GetEndpoint()?.Metadata.GetMetadata<DisableRateLimitingAttribute>() is null)
            await limits.EnforceUserAsync(context.User.UserId(), context.RequestAborted);
        await next(context);
    }
}
