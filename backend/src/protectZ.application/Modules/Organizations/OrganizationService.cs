using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using protectZ.application.Common;
using protectZ.application.Common.Audit;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Modules.Organizations;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

namespace protectZ.application.Modules.Organizations;

public sealed record OrganizationSummary(Guid Id, string Name, string Slug, OrganizationKind Kind, DateTimeOffset CreatedAt);

/// <summary>Roles and Permissions are the caller's own, so that a client can hide what the caller cannot do.</summary>
public sealed record OrganizationDetails(
    Guid Id, string Name, string Slug, OrganizationKind Kind, string Settings, DateTimeOffset CreatedAt,
    IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions);

public sealed record RoleInfo(Guid Id, string Key, string Name, IReadOnlyList<string> Permissions);

public interface IOrganizationService
{
    /// <summary>Organizations in which the user is an active member.</summary>
    Task<Page<OrganizationSummary>> ListAsync(Actor actor, int limit, Cursor? after, CancellationToken ct);

    /// <summary>The creator becomes its Owner.</summary>
    Task<OrganizationSummary> CreateAsync(Actor actor, string name, OrganizationKind kind, CancellationToken ct);

    Task<OrganizationDetails> GetAsync(Guid organizationId, Actor actor, CancellationToken ct);

    /// <param name="organizationId">Organization.</param>
    /// <param name="actor">Signed-in user.</param>
    /// <param name="name">Null keeps the current value.</param>
    /// <param name="settings">JSON object that replaces the current one. Null keeps it.</param>
    /// <param name="ct">Cancellation.</param>
    Task<OrganizationDetails> UpdateAsync(Guid organizationId, Actor actor, string? name, string? settings, CancellationToken ct);

    Task<IReadOnlyList<RoleInfo>> ListRolesAsync(Guid organizationId, Actor actor, CancellationToken ct);
}

public sealed class OrganizationService(IOrganizationSession organizations, ITenantSession tenant, IAuthLookup lookup, IUserQuota quota) : IOrganizationService
{
    public async Task<Page<OrganizationSummary>> ListAsync(Actor actor, int limit, Cursor? after, CancellationToken ct)
    {
        var page = await lookup.ForUserAsync(actor.UserId, (db, token) => db.Set<Organization>()
            .Where(o => o.Status == OrganizationStatus.Active && db.Set<OrganizationMember>().IgnoreQueryFilters()
                .Any(m => m.OrganizationId == o.Id && m.UserId == actor.UserId && m.Status == MemberStatus.Active))
            .ToPageAsync(after, limit, token), ct);
        return page.Map(Summary);
    }

    public async Task<OrganizationSummary> CreateAsync(Actor actor, string name, OrganizationKind kind, CancellationToken ct)
    {
        await quota.UseOrganizationAsync(actor, ct);
        name = name.Trim();
        var organization = new Organization { Name = name, Slug = NewSlug(name), Kind = kind };
        return await tenant.RunAsync(organization.Id, async (db, token) =>
        {
            var ownerRole = await db.Set<RoleDefinition>().Where(r => r.OrganizationId == null && r.Key == "owner").Select(r => r.Id).SingleAsync(token);
            var member = new OrganizationMember { OrganizationId = organization.Id, UserId = actor.UserId };
            db.AddRange(organization, member, new MemberRole { OrganizationId = organization.Id, MemberId = member.Id, RoleId = ownerRole });
            db.Add(actor.Entry(organization.Id, "organization.created", "organization", organization.Id, new { kind = EnumText.ToText(kind) }));
            db.AddMessage(organization.Id, actor.CorrelationId, new OrganizationCreated(organization.Id, EnumText.ToText(kind)));
            await db.SaveChangesAsync(token);
            return Summary(organization);
        }, ct);
    }

    public Task<OrganizationDetails> GetAsync(Guid organizationId, Actor actor, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.OrgRead, async (scope, token) =>
            Details(await scope.Db.Set<Organization>().SingleAsync(token), scope), ct);

    public Task<OrganizationDetails> UpdateAsync(Guid organizationId, Actor actor, string? name, string? settings, CancellationToken ct) =>
        // Exclusive, because it changes the organization row, which others hold while they wait for this member.
        organizations.RunExclusiveAsync(organizationId, actor, P.OrgManage, async (scope, token) =>
        {
            var organization = await scope.Db.Set<Organization>().SingleAsync(token);
            if (name is not null) organization.Name = name.Trim();
            if (settings is not null) organization.Settings = settings;
            var fields = scope.Db.Entry(organization).Properties.Where(p => p.IsModified).Select(p => p.Metadata.GetColumnName()).Order().ToList();
            await scope.Db.SaveChangesAsync(token);
            // Which fields, not their values: a name can be a person's, and settings can be large.
            if (fields.Count > 0) scope.Audit("organization.updated", "organization", organizationId, new { fields });
            return Details(organization, scope);
        }, ct);

    public Task<IReadOnlyList<RoleInfo>> ListRolesAsync(Guid organizationId, Actor actor, CancellationToken ct) =>
        organizations.RunAsync(organizationId, actor, P.MemberRead, async (scope, token) =>
        {
            var rows = await scope.Db.Set<RoleDefinition>().Where(r => r.OrganizationId == null)
                .Select(r => new { r.Id, r.Key, r.Name }).ToListAsync(token);
            // From the policy that is enforced. The seeded rows are tested to be equal.
            return (IReadOnlyList<RoleInfo>)[.. rows
                .Select(r => (Row: r, Role: EnumText.TryParse<Role>(r.Key))).Where(r => r.Role is not null).OrderBy(r => r.Role)
                .Select(r => new RoleInfo(r.Row.Id, r.Row.Key, r.Row.Name, [.. AccessPolicy.PermissionsOf(r.Role!.Value).Order(StringComparer.Ordinal)]))];
        }, ct);

    private static OrganizationSummary Summary(Organization o) => new(o.Id, o.Name, o.Slug, o.Kind, o.CreatedAt);

    private static OrganizationDetails Details(Organization o, OrganizationScope scope) => new(
        o.Id, o.Name, o.Slug, o.Kind, o.Settings, o.CreatedAt,
        [.. scope.Roles.Order().Select(EnumText.ToText)],
        [.. scope.Roles.SelectMany(AccessPolicy.PermissionsOf).Distinct().Order(StringComparer.Ordinal)]);

    /// <summary>The random part makes it unique without telling the caller that a name is already taken by someone else.</summary>
    private static string NewSlug(string name)
    {
        var slug = new StringBuilder();
        foreach (var c in name.ToLowerInvariant())
        {
            if (slug.Length == 40) break;
            if (char.IsAsciiLetterOrDigit(c)) slug.Append(c);
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        }
        var text = slug.ToString().Trim('-');
        return $"{(text.Length == 0 ? "org" : text)}-{RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyz23456789", 8)}";
    }
}
