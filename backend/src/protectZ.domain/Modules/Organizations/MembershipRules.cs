using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.domain.Modules.Organizations;

public enum MembershipDecision { Allowed, NotPermitted, OwnerProtected, LastOwner, NoRoles }

/// <summary>
/// Rules for changing or removing a member. <paramref name="ownerCount"/> must be read under a lock in the same
/// transaction as the change, otherwise two concurrent demotions could remove the last Owner.
/// </summary>
public static class MembershipRules
{
    public static MembershipDecision ChangeRoles(
        IReadOnlySet<Role> actor, bool actorMfa, IReadOnlySet<Role> target, IReadOnlySet<Role> newRoles, int ownerCount)
    {
        if (!AccessPolicy.IsAllowed(actor, actorMfa, P.MemberManage)) return MembershipDecision.NotPermitted;
        if (newRoles.Count == 0) return MembershipDecision.NoRoles;
        var touchesOwner = target.Contains(Role.Owner) || newRoles.Contains(Role.Owner);
        if (touchesOwner && !actor.Contains(Role.Owner)) return MembershipDecision.OwnerProtected;
        if (target.Contains(Role.Owner) && !newRoles.Contains(Role.Owner) && ownerCount <= 1) return MembershipDecision.LastOwner;
        return MembershipDecision.Allowed;
    }

    public static MembershipDecision Remove(IReadOnlySet<Role> actor, bool actorMfa, IReadOnlySet<Role> target, int ownerCount)
    {
        if (!AccessPolicy.IsAllowed(actor, actorMfa, P.MemberManage)) return MembershipDecision.NotPermitted;
        if (target.Contains(Role.Owner) && !actor.Contains(Role.Owner)) return MembershipDecision.OwnerProtected;
        if (target.Contains(Role.Owner) && ownerCount <= 1) return MembershipDecision.LastOwner;
        return MembershipDecision.Allowed;
    }
}
