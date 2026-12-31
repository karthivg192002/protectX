using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Organizations;

namespace protectZ.application.Modules.Organizations;

/// <summary>Applies <see cref="MembershipRules"/> and reports a refusal as an exception for the global handler.</summary>
public interface IMembershipService
{
    /// <param name="ownerCount">Read under a lock in the same transaction as the change; see <see cref="MembershipRules"/>.</param>
    void EnsureCanChangeRoles(
        IReadOnlySet<Role> actor, bool actorMfa, IReadOnlySet<Role> target, IReadOnlySet<Role> newRoles, int ownerCount);

    /// <inheritdoc cref="EnsureCanChangeRoles" path="/param[@name='ownerCount']"/>
    void EnsureCanRemove(IReadOnlySet<Role> actor, bool actorMfa, IReadOnlySet<Role> target, int ownerCount);
}

public sealed class MembershipService : IMembershipService
{
    public void EnsureCanChangeRoles(
        IReadOnlySet<Role> actor, bool actorMfa, IReadOnlySet<Role> target, IReadOnlySet<Role> newRoles, int ownerCount) =>
        ThrowIfRefused(MembershipRules.ChangeRoles(actor, actorMfa, target, newRoles, ownerCount));

    public void EnsureCanRemove(IReadOnlySet<Role> actor, bool actorMfa, IReadOnlySet<Role> target, int ownerCount) =>
        ThrowIfRefused(MembershipRules.Remove(actor, actorMfa, target, ownerCount));

    private static void ThrowIfRefused(MembershipDecision decision)
    {
        switch (decision)
        {
            case MembershipDecision.Allowed:
                return;
            case MembershipDecision.OwnerProtected:
                throw new ForbiddenException("Only an Owner can grant, change or remove the Owner role.", "owner_protected");
            case MembershipDecision.LastOwner:
                throw new ConflictException("An organization must keep at least one Owner.", "last_owner");
            case MembershipDecision.NoRoles:
                throw new ValidationException("roleIds", "At least one role is required.");
            default: // Deny by default, including decisions added later.
                throw new ForbiddenException("You do not have permission to manage members.");
        }
    }
}
