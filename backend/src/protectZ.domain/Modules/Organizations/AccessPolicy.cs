using System.Collections.Frozen;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.domain.Modules.Organizations;

public enum Role { Owner, Admin, Analyst, Developer, Viewer }

/// <summary>Permission matrix from spec 001. A member's permissions are the union of their roles. Deny by default.</summary>
public static class AccessPolicy
{
    private static readonly string[] Read = [P.OrgRead, P.MemberRead, P.AssetRead];

    private static readonly FrozenDictionary<Role, FrozenSet<string>> Matrix = new Dictionary<Role, string[]>
    {
        [Role.Owner] = [.. Read, P.OrgManage, P.OrgDelete, P.MemberManage, P.AssetWrite, P.ScanRun,
                        P.ScanAuthorizeActive, P.BaselineApprove, P.ActionApprove, P.AuditRead],
        [Role.Admin] = [.. Read, P.OrgManage, P.MemberManage, P.AssetWrite, P.ScanRun,
                        P.ScanAuthorizeActive, P.BaselineApprove, P.ActionApprove, P.AuditRead],
        [Role.Analyst] = [.. Read, P.AssetWrite, P.ScanRun, P.BaselineApprove, P.ActionApprove, P.AuditRead],
        [Role.Developer] = [.. Read, P.AssetWrite, P.ScanRun],
        [Role.Viewer] = Read,
    }.ToFrozenDictionary(x => x.Key, x => x.Value.ToFrozenSet(StringComparer.Ordinal));

    public static IReadOnlySet<string> PermissionsOf(Role role) => Matrix[role];

    public static bool RequiresMfa(IReadOnlySet<Role> roles) =>
        roles.Contains(Role.Owner) || roles.Contains(Role.Admin) || roles.Contains(Role.Analyst);

    /// <summary>A member holding a privileged role gets nothing until MFA is satisfied (FR-IAM-004).</summary>
    public static bool IsAllowed(IReadOnlySet<Role> roles, bool mfaSatisfied, string permission) =>
        (mfaSatisfied || !RequiresMfa(roles))
        && roles.Any(r => Matrix.TryGetValue(r, out var granted) && granted.Contains(permission));
}
