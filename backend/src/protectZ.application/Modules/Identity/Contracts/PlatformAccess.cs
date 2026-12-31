using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Persistence;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity.Contracts;

/// <summary>Checks that a request comes from a platform operator (CL-21). Every platform endpoint calls it first.</summary>
public interface IPlatformAccess
{
    /// <summary>
    /// Read from the database on every request, so that revoking takes effect at once.
    /// </summary>
    /// <exception cref="ForbiddenException">Not an operator (<c>not_platform_operator</c>), or this session did not pass MFA (<c>mfa_required</c>).</exception>
    Task RequireOperatorAsync(Guid userId, Guid sessionId, CancellationToken ct);
}

public sealed class PlatformAccess(AuthDbContext db) : IPlatformAccess
{
    public async Task RequireOperatorAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        if (!await db.Set<PlatformOperator>().AnyAsync(o => o.UserId == userId, ct))
            throw new ForbiddenException("Only platform operators can do this.", "not_platform_operator");
        if (!await db.Set<UserSession>().AnyAsync(s => s.Id == sessionId && s.UserId == userId && s.MfaVerifiedAt != null, ct))
            throw new ForbiddenException("Sign in again with your second factor first.", "mfa_required");
    }
}
