using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity.Contracts;

public sealed record UserProfile(Guid Id, string Email, string DisplayName);

/// <summary>
/// Names and addresses of users, for other modules. It does not check who asks: request only users that the caller may
/// see, such as members of an organization that was already authorized.
/// </summary>
public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, UserProfile>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);

    /// <summary>Never tell a client whether this found an account.</summary>
    Task<UserProfile?> FindByEmailAsync(string email, CancellationToken ct);
}

public sealed class UserDirectory(AuthDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserProfile>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        await db.Set<User>().Where(u => userIds.Contains(u.Id))
            .Select(u => new UserProfile(u.Id, u.Email, u.DisplayName)).ToDictionaryAsync(u => u.Id, ct);

    public Task<UserProfile?> FindByEmailAsync(string email, CancellationToken ct) =>
        db.Set<User>().Where(u => u.Email == email).Select(u => new UserProfile(u.Id, u.Email, u.DisplayName)).SingleOrDefaultAsync(ct);
}
