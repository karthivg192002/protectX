using System.Reflection;
using protectZ.application.Modules.Organizations;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Organizations;
using protectZ.domain.Modules.Organizations.Contracts;
using D = protectZ.domain.Modules.Organizations.MembershipDecision;

static HashSet<Role> R(params Role[] roles) => [.. roles];

// The expected matrix is read from the spec, so code and spec cannot drift apart.
var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json"))) root = root.Parent;
var spec = File.ReadAllLines(Path.Combine(root!.FullName, "docs/07-specifications/001-platform-foundation/spec.md"));
Role[] columns = [Role.Owner, Role.Admin, Role.Analyst, Role.Developer, Role.Viewer];
var seen = new HashSet<string>();
foreach (var line in spec.Where(l => l.StartsWith('|')))
{
    var cells = line.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
    if (cells.Length != 6 || !cells[0].Contains('.')) continue;
    var keys = cells[0] switch
    {
        "org.delete, ownership transfer" => [Permissions.OrgDelete],
        "scan.run (passive)" => [Permissions.ScanRun],
        var other => other.Split(", "),
    };
    foreach (var key in keys)
    {
        seen.Add(key);
        for (var i = 0; i < columns.Length; i++)
            Check.That(AccessPolicy.IsAllowed(R(columns[i]), true, key) == (cells[i + 1] == "✓"), $"matrix {key} {columns[i]}");
    }
}
var declared = typeof(Permissions).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
Check.That(seen.SetEquals(declared), "every declared permission is in the spec matrix");

Check.That(!AccessPolicy.IsAllowed(R(Role.Owner), false, Permissions.AssetRead), "owner without MFA denied");
Check.That(!AccessPolicy.IsAllowed(R(Role.Viewer, Role.Admin), false, Permissions.AssetRead), "mixed privileged without MFA denied");
Check.That(AccessPolicy.IsAllowed(R(Role.Developer), false, Permissions.AssetWrite), "developer needs no MFA");
Check.That(!AccessPolicy.IsAllowed(R(), true, Permissions.OrgRead), "no roles denied");
Check.That(!AccessPolicy.IsAllowed(R(Role.Owner), true, "unknown.permission"), "unknown permission denied");
Check.That(!AccessPolicy.IsAllowed(R((Role)99), true, Permissions.OrgRead), "unknown role denied");

var owner = R(Role.Owner); var admin = R(Role.Admin); var viewer = R(Role.Viewer);
Check.That(MembershipRules.ChangeRoles(admin, true, viewer, R(Role.Developer), 1) == D.Allowed, "admin changes viewer");
Check.That(MembershipRules.ChangeRoles(admin, true, viewer, owner, 1) == D.OwnerProtected, "admin cannot grant owner");
Check.That(MembershipRules.ChangeRoles(admin, true, admin, owner, 1) == D.OwnerProtected, "admin cannot self-promote");
Check.That(MembershipRules.ChangeRoles(admin, true, owner, viewer, 2) == D.OwnerProtected, "admin cannot demote owner");
Check.That(MembershipRules.ChangeRoles(owner, true, owner, admin, 1) == D.LastOwner, "last owner cannot be demoted");
Check.That(MembershipRules.ChangeRoles(owner, true, owner, admin, 2) == D.Allowed, "one of two owners can be demoted");
Check.That(MembershipRules.ChangeRoles(owner, true, viewer, R(), 1) == D.NoRoles, "empty role set rejected");
Check.That(MembershipRules.ChangeRoles(viewer, true, viewer, admin, 1) == D.NotPermitted, "viewer cannot change roles");
Check.That(MembershipRules.ChangeRoles(admin, false, viewer, admin, 1) == D.NotPermitted, "admin without MFA");
Check.That(MembershipRules.Remove(admin, true, viewer, 1) == D.Allowed, "admin removes viewer");
Check.That(MembershipRules.Remove(admin, true, owner, 2) == D.OwnerProtected, "admin cannot remove owner");
Check.That(MembershipRules.Remove(owner, true, owner, 1) == D.LastOwner, "last owner cannot be removed");
Check.That(MembershipRules.Remove(viewer, true, viewer, 1) == D.NotPermitted, "viewer cannot remove");

static string Refusal(Action action)
{
    try { action(); return "allowed"; }
    catch (DomainException e) { return $"{e.GetType().Name}:{e.Code}"; }
}
IMembershipService service = new MembershipService();
Check.That(Refusal(() => service.EnsureCanChangeRoles(admin, true, viewer, R(Role.Developer), 1)) == "allowed", "service allows change");
Check.That(Refusal(() => service.EnsureCanChangeRoles(viewer, true, viewer, admin, 1)) == "ForbiddenException:forbidden", "service not permitted");
Check.That(Refusal(() => service.EnsureCanChangeRoles(admin, true, viewer, owner, 1)) == "ForbiddenException:owner_protected", "service owner protected");
Check.That(Refusal(() => service.EnsureCanChangeRoles(owner, true, viewer, R(), 1)) == "ValidationException:validation_failed", "service no roles");
Check.That(Refusal(() => service.EnsureCanRemove(admin, true, viewer, 1)) == "allowed", "service allows removal");
Check.That(Refusal(() => service.EnsureCanRemove(owner, true, owner, 1)) == "ConflictException:last_owner", "service last owner");

return Check.Summary("Organizations");
