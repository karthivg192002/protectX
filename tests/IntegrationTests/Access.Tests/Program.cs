using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Identity;
using protectZ.application.Modules.Organizations;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Common.Audit;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Organizations;
using P = protectZ.domain.Modules.Organizations.Contracts.Permissions;

// Run through scripts/test-database.sh. TC-ORG-001, 002, 003; AC-007 to AC-010.
await using var api = await TestApi.StartAsync();
var (time, mail) = (api.Time, api.Mail);
Task<Reply> Send(string method, string path, Person? person, object? body = null, Guid? org = null) => api.Send(method, path, person, body, org);
Task<Person> NewPerson(string name, bool mfa = true) => api.NewPerson(name, mfa);
Task<Person> SignIn(Guid userId, string email, bool mfa) => api.SignIn(userId, email, mfa);
Task<T> InTenant<T>(Guid org, Func<ProtectZDbContext, Task<T>> work) => api.InTenant(org, work);
Task<Guid> NewOrganization(Person owner, string kind = "organization", string name = "Acme") => api.NewOrganization(owner, kind, name);
Task<Guid> Join(Guid org, Person person, Role role) => api.Join(org, person, role);
void Is(Reply r, HttpStatusCode status, string name, string? code = null) => r.Is(status, name, code);
var roleIds = new Dictionary<Role, Guid>();

// --- Organizations (AC-007)
var ann = await NewPerson("ann");
var bob = await NewPerson("bob");
var created = await Send("POST", "organizations", ann, new { name = "  Acme & Söhne  ", kind = "organization" });
Is(created, HttpStatusCode.Created, "create organization");
var acme = created.Id;
Check.That(created.Text("name") == "Acme & Söhne" && created.Text("slug").StartsWith("acme-s-hne-", StringComparison.Ordinal), "name is trimmed and slug derived");
foreach (var role in (await Send("GET", "roles", ann, org: acme)).Items) roleIds[Enum.Parse<Role>(role.GetProperty("key").GetString()!, true)] = role.GetProperty("id").GetGuid();
Check.That(roleIds.Count == 5, "five roles are listed");
var details = await Send("GET", $"organizations/{acme}", ann);
Check.That(details.Status == HttpStatusCode.OK && details.Body!.Value.GetProperty("roles")[0].GetString() == "owner"
    && details.Body.Value.GetProperty("permissions").GetArrayLength() == 12, $"creator is Owner with all permissions: {details.Body}");
var bobs = await NewOrganization(bob, "personal", "Bob");
Check.That((await Send("GET", "organizations", ann)).Items.Select(o => o.GetProperty("id").GetGuid()).SequenceEqual([acme])
    && (await Send("GET", "organizations", bob)).Items.Single().GetProperty("kind").GetString() == "personal", "each user lists only their own");
var second = await NewOrganization(ann, name: "Second");
var page1 = await Send("GET", "organizations?limit=1", ann);
var page2 = await Send("GET", $"organizations?limit=1&cursor={page1.Text("nextCursor")}", ann);
Check.That(page1.Items.Single().GetProperty("id").GetGuid() == second && page2.Items.Single().GetProperty("id").GetGuid() == acme
    && page2.Body!.Value.GetProperty("nextCursor").ValueKind == JsonValueKind.Null, "organization list pages");
Is(await Send("POST", "organizations", ann, new { name = "   ", kind = "personal" }), HttpStatusCode.BadRequest, "blank name");
Is(await Send("POST", "organizations", ann, new { name = "x", kind = "other" }), HttpStatusCode.BadRequest, "unknown kind");

var changed = await Send("PATCH", $"organizations/{acme}", ann, new { settings = new { theme = "dark" } });
Check.That(changed.Text("name") == "Acme & Söhne" && changed.Body!.Value.GetProperty("settings").GetProperty("theme").GetString() == "dark", "left out fields stay");
Check.That((await Send("PATCH", $"organizations/{acme}", ann, new { name = "Acme" })).Body!.Value.GetProperty("settings").GetProperty("theme").GetString() == "dark", "settings stay when the name changes");
foreach (var bad in new object[] { new { settings = "text" }, new { settings = new[] { 1 } }, new { settings = new { a = "\0" } }, new { settings = new { a = new string('x', 17000) } }, new { name = " " }, new { name = "" } })
    Is(await Send("PATCH", $"organizations/{acme}", ann, bad), HttpStatusCode.BadRequest, $"bad change {string.Concat(JsonSerializer.Serialize(bad).Take(40))}");

// --- Every endpoint against every role (AC-009). A new endpoint fails here until it is added.
var none = Guid.NewGuid();
Role[] everyone = [.. Enum.GetValues<Role>()], managers = [Role.Owner, Role.Admin], writers = [Role.Owner, Role.Admin, Role.Analyst, Role.Developer], approvers = [Role.Owner, Role.Admin, Role.Analyst];
// Requests that pass the permission check but change nothing, with the answer they then get.
(string Endpoint, Role[] Allowed, object? Body, HttpStatusCode Answer)[] tenantEndpoints =
[
    ("GET organizations/{id:guid}", everyone, null, HttpStatusCode.OK),
    ("PATCH organizations/{id:guid}", managers, new { }, HttpStatusCode.OK),
    ("GET organizations/{id:guid}/invitations", managers, null, HttpStatusCode.OK),
    ("POST organizations/{id:guid}/invitations", managers, new { email = "x@test.example", roleId = none }, HttpStatusCode.BadRequest),
    ("DELETE organizations/{id:guid}/invitations/{invitationId:guid}", managers, null, HttpStatusCode.NotFound),
    ("GET members", everyone, null, HttpStatusCode.OK),
    ("GET members/{id:guid}", everyone, null, HttpStatusCode.NotFound),
    ("PATCH members/{id:guid}", managers, new { roleIds = new[] { none } }, HttpStatusCode.NotFound),
    ("DELETE members/{id:guid}", managers, null, HttpStatusCode.NotFound),
    ("GET roles", everyone, null, HttpStatusCode.OK),
    ("GET assets", everyone, null, HttpStatusCode.OK),
    ("POST assets", writers, new { type = "domain", name = "x", identifier = "not a domain" }, HttpStatusCode.BadRequest),
    ("GET assets/{id:guid}", everyone, null, HttpStatusCode.NotFound),
    ("PATCH assets/{id:guid}", writers, new { }, HttpStatusCode.NotFound),
    ("POST assets/{id:guid}/archive", writers, null, HttpStatusCode.NotFound),
    ("POST assets/{id:guid}/restore", writers, null, HttpStatusCode.NotFound),
    ("GET assets/{id:guid}/history", everyone, null, HttpStatusCode.NotFound),
    ("GET assets/tags", everyone, null, HttpStatusCode.OK),
    ("GET dashboard/summary", everyone, null, HttpStatusCode.OK),
    ("GET audit-logs", [Role.Owner, Role.Admin, Role.Analyst], null, HttpStatusCode.OK),
    ("GET audit-logs/verification", [Role.Owner, Role.Admin, Role.Analyst], null, HttpStatusCode.OK),
    ("GET agents", everyone, null, HttpStatusCode.OK),
    ("GET agents/{id:guid}", everyone, null, HttpStatusCode.NotFound),
    ("POST agents/enrollment-tokens", approvers, new { assetId = none }, HttpStatusCode.BadRequest),
    ("POST agents/{id:guid}/revoke", approvers, null, HttpStatusCode.NotFound),
    ("POST integrity/directories", approvers, new { agentId = none, path = "/srv" }, HttpStatusCode.NotFound),
    ("PATCH integrity/directories/{id:guid}", approvers, new { }, HttpStatusCode.NotFound),
    ("GET integrity/directories/{id:guid}/baselines", everyone, null, HttpStatusCode.NotFound),
    ("POST integrity/directories/{id:guid}/baselines", approvers, new { reason = "test" }, HttpStatusCode.NotFound),
    ("GET integrity/overview", everyone, null, HttpStatusCode.OK),
    ("GET integrity/changes", everyone, null, HttpStatusCode.OK),
    ("POST integrity/changes/{id:guid}/approve", approvers, new { reason = "test" }, HttpStatusCode.NotFound),
    ("POST integrity/changes/{id:guid}/confirm-malicious", approvers, new { reason = "test" }, HttpStatusCode.NotFound),
    ("GET notifications", everyone, null, HttpStatusCode.OK),
    ("GET notifications/unread-count", everyone, null, HttpStatusCode.OK),
    ("POST notifications/read", everyone, new { }, HttpStatusCode.OK),
    ("GET notifications/preferences", everyone, null, HttpStatusCode.OK),
    ("PUT notifications/preferences", everyone, new { inApp = true, email = false }, HttpStatusCode.OK),
];
string[] signedIn = ["GET organizations", "POST organizations", "POST invitations/accept",
    "GET auth/me", "GET auth/sessions", "DELETE auth/sessions/{id:guid}", "POST auth/mfa/enrol", "POST auth/mfa/confirm", "POST auth/mfa/disable"];
string[] anonymous = ["POST auth/register", "POST auth/verify-email", "POST auth/login", "POST auth/refresh", "POST auth/logout",
    "POST auth/mfa/verify", "POST auth/password/forgot", "POST auth/password/reset", "POST auth/unlock"];
// Platform operators only (CL-21), with the answer an operator gets.
(string Endpoint, object? Body, HttpStatusCode Answer)[] platformEndpoints =
[
    ("GET platform/users", null, HttpStatusCode.OK),
    ("GET platform/activity", null, HttpStatusCode.OK),
    ("GET platform/organizations", null, HttpStatusCode.OK),
    ("POST platform/users/{id:guid}/disable", new { reason = "test" }, HttpStatusCode.NotFound),
    ("POST platform/users/{id:guid}/enable", new { reason = "test" }, HttpStatusCode.NotFound),
    ("POST platform/users/{id:guid}/unlock", new { reason = "test" }, HttpStatusCode.NotFound),
    ("POST platform/users/{id:guid}/end-sessions", new { reason = "test" }, HttpStatusCode.NotFound),
    ("POST platform/users/{id:guid}/reset-mfa", new { reason = "test" }, HttpStatusCode.NotFound),
    ("GET platform/organizations/{id:guid}/audit-verification", null, HttpStatusCode.OK),
];
var actual = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
    .Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is not null && e.RoutePattern.RawText!.TrimStart('/').StartsWith("api/v1/", StringComparison.Ordinal))
    .SelectMany(e => e.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods.Select(m =>
        (Name: $"{m} {e.RoutePattern.RawText!.TrimStart('/')["api/v1/".Length..]}", Open: e.Metadata.GetMetadata<IAllowAnonymous>() is not null))).ToList();
var listed = tenantEndpoints.Select(e => e.Endpoint).Concat(signedIn).Concat(anonymous).Concat(platformEndpoints.Select(e => e.Endpoint)).ToHashSet();
Check.That(actual.Select(a => a.Name).ToHashSet().SetEquals(listed),
    $"endpoints listed in this test and in the API differ: {string.Join("; ", actual.Select(a => a.Name).ToHashSet().Except(listed).Concat(listed.Except(actual.Select(a => a.Name))))}");
// Agents sign their requests; IAgentIngress checks that (FileIntegrity.Tests). Nothing else may be outside /api/v1.
Check.That(api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
    .Select(e => e.RoutePattern.RawText!.TrimStart('/')).Where(r => !r.StartsWith("api/v1/", StringComparison.Ordinal) && !r.StartsWith("health", StringComparison.Ordinal))
    .ToHashSet().SetEquals(["api/agent/v1/enrol", "api/agent/v1/renew", "api/agent/v1/heartbeat", "api/agent/v1/settings", "api/agent/v1/events"]), "only agents have endpoints outside /api/v1");
Check.That(actual.Where(a => a.Open).Select(a => a.Name).ToHashSet().SetEquals(anonymous), "only the expected endpoints are open");

Task<Reply> Call(string endpoint, object? body, Person? person, Guid org)
{
    var (method, path) = (endpoint.Split(' ')[0], endpoint.Split(' ')[1]);
    path = path.Replace("organizations/{id:guid}", $"organizations/{org}").Replace("{id:guid}", $"{none}").Replace("{invitationId:guid}", $"{none}");
    return Send(method, path, person, body, path.StartsWith("organizations", StringComparison.Ordinal) ? null : org);
}
var grid = await NewOrganization(ann, name: "Grid");
var people = new Dictionary<(Role, bool), Person>();
foreach (var role in everyone)
{
    var person = await NewPerson($"grid-{role}");
    await Join(grid, person, role);
    people[(role, true)] = person;
    people[(role, false)] = await SignIn(person.Id, person.Email, false);
}
await Task.WhenAll(tenantEndpoints.Select(async e =>
{
    foreach (var ((role, mfa), person) in people)
    {
        var reply = await Call(e.Endpoint, e.Body, person, grid);
        var name = $"{e.Endpoint} as {role}, MFA {mfa}";
        if (!e.Allowed.Contains(role)) Is(reply, HttpStatusCode.Forbidden, name, "forbidden");
        else if (!mfa && (role is Role.Owner or Role.Admin or Role.Analyst)) Is(reply, HttpStatusCode.Forbidden, name, "mfa_required");
        else Is(reply, e.Answer, name);
    }
    // AC-010: another tenant's organization looks the same as one that does not exist.
    Is(await Call(e.Endpoint, e.Body, bob, grid), HttpStatusCode.NotFound, $"{e.Endpoint} of another tenant", "not_found");
    var missing = await Call(e.Endpoint, e.Body, bob, Guid.NewGuid());
    var foreign = await Call(e.Endpoint, e.Body, bob, grid);
    Check.That(missing.Status == foreign.Status && missing.Comparable == foreign.Comparable, $"{e.Endpoint}: other tenant equals missing");
    Is(await Call(e.Endpoint, e.Body, bob, Guid.Empty), HttpStatusCode.NotFound, $"{e.Endpoint} with empty ID");
}));
foreach (var endpoint in tenantEndpoints.Select(e => e.Endpoint).Concat(signedIn).Concat(platformEndpoints.Select(e => e.Endpoint)))
    Is(await Call(endpoint, new { }, null, grid), HttpStatusCode.Unauthorized, $"{endpoint} without sign-in");
Is(await Send("GET", "members", ann), HttpStatusCode.BadRequest, "organization header missing");
var memberOfGrid = (await Send("GET", "members", people[(Role.Viewer, false)], org: grid)).Items[0].GetProperty("id").GetGuid();
Is(await Send("GET", $"members/{memberOfGrid}", ann, org: acme), HttpStatusCode.NotFound, "member of another organization of the same user");
Is(await Send("DELETE", $"members/{memberOfGrid}", bob, org: bobs), HttpStatusCode.NotFound, "delete member of another tenant");

// Every role and permission through the gate that all modules use. Written out from spec 001, not read from the code.
var matrix = new Dictionary<string, string>
{
    [P.OrgRead] = "OAYDV", [P.OrgManage] = "OA", [P.OrgDelete] = "O", [P.MemberRead] = "OAYDV", [P.MemberManage] = "OA",
    [P.AssetRead] = "OAYDV", [P.AssetWrite] = "OAYD", [P.ScanRun] = "OAYD", [P.ScanAuthorizeActive] = "OA",
    [P.BaselineApprove] = "OAY", [P.ActionApprove] = "OAY", [P.AuditRead] = "OAY",
};
foreach (var (permission, letters) in matrix)
    foreach (var ((role, mfa), person) in people)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var ran = false;
        string? code = null;
        try
        {
            await scope.ServiceProvider.GetRequiredService<IOrganizationSession>()
                .RunAsync(grid, new Actor(person.Id, mfa, "test"), permission, (_, _) => Task.FromResult(ran = true), default);
        }
        catch (ForbiddenException e) { code = e.Code; }
        var letter = role == Role.Analyst ? 'Y' : role.ToString()[0];
        var expected = !letters.Contains(letter) ? "forbidden" : !mfa && "OAY".Contains(letter) ? "mfa_required" : null;
        Check.That(ran == (expected is null) && code == expected, $"{permission} for {role}, MFA {mfa}: {code}");
    }

// --- Members and roles
var admin = await NewPerson("admin");
var viewer = await NewPerson("viewer");
var adminId = await Join(acme, admin, Role.Admin);
var viewerId = await Join(acme, viewer, Role.Viewer);
var annId = (await Send("GET", "members", ann, org: acme)).Items.Single(m => m.GetProperty("email").GetString() == ann.Email).GetProperty("id").GetGuid();
Task<Reply> SetRoles(Person by, Guid member, params Guid[] roles) => Send("PATCH", $"members/{member}", by, new { roleIds = roles }, acme);

Is(await SetRoles(admin, adminId, roleIds[Role.Owner]), HttpStatusCode.Forbidden, "Admin cannot become Owner", "owner_protected");
Is(await SetRoles(admin, viewerId, roleIds[Role.Owner]), HttpStatusCode.Forbidden, "Admin cannot make an Owner", "owner_protected");
Is(await SetRoles(admin, annId, roleIds[Role.Viewer]), HttpStatusCode.Forbidden, "Admin cannot demote an Owner", "owner_protected");
Is(await Send("DELETE", $"members/{annId}", admin, org: acme), HttpStatusCode.Forbidden, "Admin cannot remove an Owner", "owner_protected");
Is(await SetRoles(ann, annId, roleIds[Role.Admin]), HttpStatusCode.Conflict, "last Owner cannot step down", "last_owner");
Is(await Send("DELETE", $"members/{annId}", ann, org: acme), HttpStatusCode.Conflict, "last Owner cannot leave", "last_owner");
Is(await SetRoles(ann, viewerId), HttpStatusCode.BadRequest, "at least one role");
Is(await SetRoles(ann, viewerId, roleIds[Role.Viewer], none), HttpStatusCode.BadRequest, "unknown role");
var two = await SetRoles(admin, viewerId, roleIds[Role.Developer], roleIds[Role.Viewer], roleIds[Role.Viewer]);
Check.That(two.Status == HttpStatusCode.OK && two.Body!.Value.GetProperty("roles").GetArrayLength() == 2, $"two roles: {two.Body}");
Is(await SetRoles(admin, viewerId, roleIds[Role.Analyst]), HttpStatusCode.OK, "roles replaced");
var weak = await SignIn(viewer.Id, viewer.Email, false);
Is(await Send("GET", "members", weak, org: acme), HttpStatusCode.Forbidden, "promotion applies to the running session at once", "mfa_required");
Is(await SetRoles(admin, viewerId, roleIds[Role.Viewer]), HttpStatusCode.OK, "demoted");
Is(await Send("GET", $"organizations/{acme}/invitations", viewer), HttpStatusCode.Forbidden, "demotion applies at once");
Is(await Send("DELETE", $"members/{viewerId}", admin, org: acme), HttpStatusCode.NoContent, "member removed");
Is(await Send("GET", "members", viewer, org: acme), HttpStatusCode.NotFound, "removed member is out although the token is still valid");
Check.That((await Send("GET", "organizations", viewer)).Items.Count == 0, "removed member no longer lists the organization");

for (var i = 0; i < 8; i++)
{
    var org = await NewOrganization(ann, name: "Race");
    var bobMember = await Join(org, bob, Role.Owner);
    var annMember = (await Send("GET", "members", bob, org: org)).Items.Single(m => m.GetProperty("userId").GetGuid() == ann.Id).GetProperty("id").GetGuid();
    var demote = new { roleIds = new[] { roleIds[Role.Viewer] } };
    var both = i % 2 == 0
        ? await Task.WhenAll(Send("PATCH", $"members/{bobMember}", ann, demote, org), Send("PATCH", $"members/{annMember}", bob, demote, org))
        : await Task.WhenAll(Send("DELETE", $"members/{bobMember}", bob, org: org), Send("DELETE", $"members/{annMember}", ann, org: org));
    var owners = await InTenant(org, db => db.Set<MemberRole>().CountAsync(r => r.RoleId == roleIds[Role.Owner]));
    Check.That(owners == 1 && both.Count(r => (int)r.Status < 300) == 1 && both.All(r => (int)r.Status < 500), $"one Owner stays when two act at once: {owners}, {both[0].Status}, {both[1].Status}");
}

// --- Invitations (AC-008)
var carl = await NewPerson("carl", mfa: false);
Task<Reply> Invite(Person by, string email, Role role = Role.Viewer, Guid? org = null) =>
    Send("POST", $"organizations/{org ?? acme}/invitations", by, new { email, roleId = roleIds[role] });
Task<Reply> Accept(Person by, string token) => Send("POST", "invitations/accept", by, new { token });

Is(await Invite(admin, "o@test.example", Role.Owner), HttpStatusCode.Forbidden, "Admin cannot invite an Owner", "owner_protected");
Is(await Invite(admin, "ANN@test.example"), HttpStatusCode.Conflict, "already a member", "already_member");
Is(await Invite(admin, "not an address"), HttpStatusCode.BadRequest, "bad address");
var elsewhere = await Invite(admin, "BOB@test.example");
var unknown = await Invite(admin, "unknown@test.example");
Check.That(elsewhere.Status == HttpStatusCode.Created && unknown.Status == HttpStatusCode.Created
    && elsewhere.Body!.Value.EnumerateObject().Select(p => p.Name).SequenceEqual(unknown.Body!.Value.EnumerateObject().Select(p => p.Name)), "an account elsewhere is not revealed");

var invited = await Invite(admin, "Carl@test.example", Role.Developer);
var link = mail.Token("Carl@test.example");
Check.That(invited.Status == HttpStatusCode.Created && !invited.Body.ToString()!.Contains(link), "token is only in the email");
Check.That(mail.Last("Carl@test.example").Text.Contains("https://app.example.test/invitations/accept#token="), "link in the email");
var linkHash = SHA256.HashData(Encoding.UTF8.GetBytes(link));
Check.That(await InTenant(acme, db => db.Set<Invitation>().CountAsync(i => i.TokenHash == linkHash)) == 1, "only the hash is stored");
Is(await Accept(bob, link), HttpStatusCode.Forbidden, "someone else cannot use the link", "invitation_for_other_address");
var tries = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Accept(carl, link)));
Check.That(tries.Count(r => r.Status == HttpStatusCode.NoContent) == 1 && tries.Count(r => r.Status == HttpStatusCode.BadRequest) == 4,
    $"works once, also in parallel: {string.Join(",", tries.Select(r => r.Status))}");
Is(await Accept(carl, link), HttpStatusCode.BadRequest, "used link");
var carlsRoles = (await Send("GET", $"organizations/{acme}", carl)).Body!.Value.GetProperty("roles");
Check.That(carlsRoles.GetArrayLength() == 1 && carlsRoles[0].GetString() == "developer", "member has the invited role");
Is(await Accept(carl, "wrong"), HttpStatusCode.BadRequest, "unknown link");

var dora = await NewPerson("dora", mfa: false);
await Invite(admin, dora.Email);
var old = mail.Token(dora.Email);
await Invite(admin, dora.Email, Role.Developer);
Is(await Accept(dora, old), HttpStatusCode.BadRequest, "replaced link");
var open = (await Send("GET", $"organizations/{acme}/invitations", admin)).Items.Where(i => i.GetProperty("email").GetString() == dora.Email).ToList();
Check.That(open.Count == 1, "one open invitation per address");
var invitationId = open.Single().GetProperty("id").GetGuid();
Is(await Send("DELETE", $"organizations/{bobs}/invitations/{invitationId}", bob), HttpStatusCode.NotFound, "cancel an invitation of another tenant");
Is(await Send("DELETE", $"organizations/{acme}/invitations/{invitationId}", admin), HttpStatusCode.NoContent, "cancel");
Is(await Accept(dora, mail.Token(dora.Email)), HttpStatusCode.BadRequest, "cancelled link");
time.Offset = -TimeSpan.FromDays(7) - TimeSpan.FromSeconds(1);
await Invite(admin, dora.Email);
var expired = mail.Token(dora.Email);
time.Offset = TimeSpan.Zero;
Is(await Accept(dora, expired), HttpStatusCode.BadRequest, "expired link");
await Invite(admin, dora.Email);
await Join(acme, dora, Role.Viewer);
Is(await Accept(dora, mail.Token(dora.Email)), HttpStatusCode.Conflict, "already joined another way", "already_member");

// The inviter's rights are checked again when the invitation is used (review finding R10).
{
    var home = await NewOrganization(ann, name: "Rights");
    var (gus, hal, ina) = (await NewPerson("gus"), await NewPerson("hal", mfa: false), await NewPerson("ina", mfa: false));
    var gusId = await Join(home, gus, Role.Admin);
    await Invite(gus, hal.Email, org: home);
    await Invite(gus, ina.Email, org: home);
    var (halsLink, inasLink) = (mail.Token(hal.Email), mail.Token(ina.Email));
    Is(await Send("PATCH", $"members/{gusId}", ann, new { roleIds = new[] { roleIds[Role.Viewer] } }, home), HttpStatusCode.OK, "demote the inviter");
    Is(await Accept(hal, halsLink), HttpStatusCode.BadRequest, "an invitation ends with the inviter's right to invite");
    Is(await Send("PATCH", $"members/{gusId}", ann, new { roleIds = new[] { roleIds[Role.Admin] } }, home), HttpStatusCode.OK, "restore the inviter");
    Is(await Accept(hal, halsLink), HttpStatusCode.NoContent, "and works while the inviter has it");
    Is(await Send("DELETE", $"members/{gusId}", ann, org: home), HttpStatusCode.NoContent, "remove the inviter");
    Is(await Accept(ina, inasLink), HttpStatusCode.BadRequest, "an invitation of someone who left is not valid");
}

// Removing a member waits for a change that the member is making right now (review finding R9).
{
    var home = await NewOrganization(ann, name: "Waiting");
    var kay = await NewPerson("kay", mfa: false);
    var kayId = await Join(home, kay, Role.Developer);
    await using var app = new NpgsqlConnection(TestApi.Connection("app"));
    await app.OpenAsync();
    await using var change = await app.BeginTransactionAsync();
    await new NpgsqlCommand($"select set_config('app.tenant_id', '{home}', true); select 1 from organization_members where id = '{kayId}' for share", app, change).ExecuteNonQueryAsync();
    var removal = Send("DELETE", $"members/{kayId}", ann, org: home);
    Check.That(await Task.WhenAny(removal, Task.Delay(700)) != removal, "removal waits for the member's own change");
    Is(await Send("GET", "members", kay, org: home), HttpStatusCode.OK, "reading does not wait");
    await change.CommitAsync();
    Is(await removal, HttpStatusCode.NoContent, "and then goes on");
    Is(await Send("GET", "members", kay, org: home), HttpStatusCode.NotFound, "the member is out");
}

var evil = await NewOrganization(bob, name: "Pay now http://evil.example/x @you");
await Invite(bob, dora.Email, org: evil);
Check.That(!mail.Last(dora.Email).Text.Contains("evil.example") && mail.Last(dora.Email).Text.Contains("Pay now"), "organization name cannot add a link to the email");
var flood = new List<Reply>();
for (var i = 0; i < 50; i++) flood.Add(await Invite(bob, $"flood{i}@test.example", org: evil));
Check.That(flood.Count(r => r.Status == HttpStatusCode.Created) == 49 && flood[^1].Status == HttpStatusCode.TooManyRequests && flood[^1].Code == "invitation_limit", $"at most 50 per hour: {flood[^1].Status}");

// --- An organization that is being deleted
await InTenant(evil, db => db.Set<Organization>().ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrganizationStatus.PendingDeletion)));
Is(await Send("GET", $"organizations/{evil}", bob), HttpStatusCode.NotFound, "organization being deleted is closed");
Is(await Accept(dora, mail.Token(dora.Email)), HttpStatusCode.BadRequest, "and cannot be joined");
Check.That((await Send("GET", "organizations", bob)).Items.All(o => o.GetProperty("id").GetGuid() != evil), "and is not listed");

// --- Audit log (AC-011, AC-013). Every request that changes tenant data, with the entry it must leave.
var eve = await NewPerson("eve");
var finn = await NewPerson("finn");
var log = await NewOrganization(eve, "personal", "Eve Private Name");
var finnId = await Join(log, finn, Role.Viewer);
async Task<List<JsonElement>> Audit(string query = "?limit=100") => (await Send("GET", $"audit-logs{query}", eve, org: log)).Items;
async Task<JsonElement> Verification() => (await Send("GET", "audit-logs/verification", eve, org: log)).Body!.Value;
var first = (await Audit()).Single();
Check.That(first.GetProperty("action").GetString() == "organization.created" && first.GetProperty("targetId").GetGuid() == log
    && first.GetProperty("data").GetProperty("kind").GetString() == "personal", $"creation is recorded: {first}");

Guid lastInvitation = default;
async Task<Reply> InviteTo(Person person) { var reply = await Invite(eve, person.Email, org: log); lastInvitation = reply.Id; return reply; }
Guid asset = default;
async Task<Reply> Register() { var reply = await Send("POST", "assets", eve, new { type = "domain", name = "Eve Private Name", identifier = "private.example" }, log); asset = reply.Id; return reply; }
(string Endpoint, string Action, Person By, Func<Task<Reply>> Do, Func<Guid> Target, string Data)[] audited =
[
    ("PATCH organizations/{id:guid}", "organization.updated", eve, () => Send("PATCH", $"organizations/{log}", eve, new { name = "Eve Other Name", settings = new { a = 1 } }), () => log, """{"fields":["name","settings"]}"""),
    ("PATCH members/{id:guid}", "member.roles_changed", eve, () => Send("PATCH", $"members/{finnId}", eve, new { roleIds = new[] { roleIds[Role.Developer], roleIds[Role.Analyst] } }, log), () => finn.Id, """{"to":["analyst","developer"],"from":["viewer"]}"""),
    ("DELETE members/{id:guid}", "member.removed", eve, () => Send("DELETE", $"members/{finnId}", eve, org: log), () => finn.Id, """{"roles":["analyst","developer"]}"""),
    ("POST organizations/{id:guid}/invitations", "invitation.created", eve, () => InviteTo(finn), () => lastInvitation, """{"role":"viewer","replacedEarlier":false}"""),
    ("POST organizations/{id:guid}/invitations", "invitation.created", eve, () => InviteTo(finn), () => lastInvitation, """{"role":"viewer","replacedEarlier":true}"""),
    ("DELETE organizations/{id:guid}/invitations/{invitationId:guid}", "invitation.cancelled", eve, () => Send("DELETE", $"organizations/{log}/invitations/{lastInvitation}", eve), () => lastInvitation, "{}"),
    ("POST assets", "asset.registered", eve, Register, () => asset, """{"type":"domain"}"""),
    ("PATCH assets/{id:guid}", "asset.updated", eve, () => api.Send("PATCH", $"assets/{asset}", eve, new { name = "Other", tags = new[] { "finn" } }, log, "\"1\""), () => asset, """{"fields":["name","tags"]}"""),
    ("POST assets/{id:guid}/archive", "asset.archived", eve, () => Send("POST", $"assets/{asset}/archive", eve, org: log), () => asset, "{}"),
    ("POST assets/{id:guid}/restore", "asset.restored", eve, () => Send("POST", $"assets/{asset}/restore", eve, org: log), () => asset, "{}"),
];
// The first ones are checked by FileIntegrity.Tests. Marking an alert as read is not a change worth a record.
string[] auditedElsewhere = ["POST agents/enrollment-tokens", "POST agents/{id:guid}/revoke", "POST integrity/directories", "PATCH integrity/directories/{id:guid}",
    "POST integrity/directories/{id:guid}/baselines", "POST integrity/changes/{id:guid}/approve", "POST integrity/changes/{id:guid}/confirm-malicious",
    "PUT notifications/preferences", "POST notifications/read"];
Check.That(tenantEndpoints.Select(e => e.Endpoint).Where(e => !e.StartsWith("GET ", StringComparison.Ordinal)).ToHashSet().SetEquals(audited.Select(a => a.Endpoint).Concat(auditedElsewhere)),
    "every endpoint that changes tenant data is in the audit test");
async Task Leaves(string action, Person by, Func<Task<Reply>> change, Func<Guid> target, string data)
{
    var before = (await Audit()).Count;
    var reply = await change();
    var entries = await Audit();
    var e = entries[0];
    Check.That((int)reply.Status < 300 && entries.Count == before + 1 && e.GetProperty("action").GetString() == action
        && e.GetProperty("actorId").GetGuid() == by.Id && e.GetProperty("actorName").GetString() == by.Email.Split('@')[0]
        && e.GetProperty("targetId").GetGuid() == target() && JsonElement.DeepEquals(e.GetProperty("data"), JsonDocument.Parse(data).RootElement)
        && e.GetProperty("correlationId").GetString()!.Length > 0, $"{action} leaves one entry: {(int)reply.Status}, {before} to {entries.Count}, {e}");
}
foreach (var a in audited) await Leaves(a.Action, a.By, a.Do, a.Target, a.Data);
await InviteTo(finn);
await Leaves("invitation.accepted", finn, () => Accept(finn, mail.Token(finn.Email)), () => lastInvitation, """{"role":"viewer"}""");
Check.That((await Audit($"?targetId={finn.Id}")).All(e => e.GetProperty("targetName").GetString() == "finn"), "names of members are shown");

var quiet = (await Audit()).Count;
var eveId = (await Send("GET", "members", eve, org: log)).Items.Single(m => m.GetProperty("userId").GetGuid() == eve.Id).GetProperty("id").GetGuid();
Is(await Send("DELETE", $"members/{eveId}", eve, org: log), HttpStatusCode.Conflict, "refused change");
Is(await Send("PATCH", $"organizations/{log}", eve, new { name = "Eve Other Name" }), HttpStatusCode.OK, "change to the same name");
Is(await Send("PATCH", $"members/{eveId}", eve, new { roleIds = new[] { roleIds[Role.Owner] } }, log), HttpStatusCode.OK, "change to the same role");
Check.That((await Audit()).Count == quiet, "refused and empty changes leave no entry");
// Something a member may not do is recorded, once an hour for each permission.
{
    var gina = await NewPerson("gina");
    await Join(log, gina, Role.Viewer);
    var countBefore = (await Audit()).Count;
    await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Send("POST", "assets", gina, new { type = "domain", name = "x", identifier = "x.example" }, log)));
    Is(await Send("GET", "audit-logs", gina, org: log), HttpStatusCode.Forbidden, "Viewer cannot read the audit log");
    Is(await Send("GET", "members", bob, org: log), HttpStatusCode.NotFound, "outsider");
    var refused = (await Audit()).Take((await Audit()).Count - countBefore).ToList();
    Check.That(refused.Count == 2 && refused.All(e => e.GetProperty("action").GetString() == "access.refused" && e.GetProperty("actorId").GetGuid() == gina.Id)
        && refused.Select(e => e.GetProperty("data").GetProperty("permission").GetString()).Order().SequenceEqual(["asset.write", "audit.read"]),
        $"refused attempts are recorded once: {string.Join("; ", refused)}");
    Check.That((await Verification()).GetProperty("valid").GetBoolean(), "and the chain stays valid");
}
var stored = await InTenant(log, db => db.Set<protectZ.domain.Common.Audit.AuditLog>().Select(a => a.Data).ToListAsync());
Check.That(!stored.Any(d => d.Contains('@') || d.Contains("Private") || d.Contains("Other") || d.Contains("finn")), "no names or addresses are stored");

// Filters
var all = await Audit();
Check.That((await Audit("?action=member.removed")).Count == 1 && (await Audit($"?actorId={finn.Id}")).Count == 1 && (await Audit($"?targetId={finn.Id}")).Count == 2, "filter by action, actor and target");
string When(int i) => Uri.EscapeDataString(all[i].GetProperty("createdAt").GetDateTimeOffset().ToOffset(TimeSpan.FromHours(5.5)).ToString("O"));
Check.That((await Audit($"?from={When(3)}&to={When(1)}")).Select(e => e.GetProperty("sequence").GetInt64()).SequenceEqual([all[2].GetProperty("sequence").GetInt64(), all[3].GetProperty("sequence").GetInt64()]), "filter by time, in another time zone");
foreach (var bad in new[] { "?from=yesterday", "?actorId=x", "?action=%00", "?limit=101" })
    Is(await Send("GET", $"audit-logs{bad}", eve, org: log), HttpStatusCode.BadRequest, $"bad filter {bad}");
var pageOne = await Send("GET", "audit-logs?limit=2", eve, org: log);
Check.That((await Audit($"?limit=100&cursor={pageOne.Text("nextCursor")}")).Count == all.Count - 2, "audit log pages");

// Many at once: no lost entries, no gaps, no deadlocks.
var parallel = await Task.WhenAll(Enumerable.Range(0, 24).Select(i => (i % 3) switch
{
    0 => Invite(eve, "same@test.example", org: log),
    1 => Invite(eve, $"many{i}@test.example", org: log),
    _ => Send("PATCH", $"organizations/{log}", eve, new { name = $"Name {i}" }),
}));
var open2 = (await Send("GET", $"organizations/{log}/invitations", eve)).Items.Select(i => i.GetProperty("id").GetGuid()).ToList();
var mixed = await Task.WhenAll(open2.Select(id => Send("DELETE", $"organizations/{log}/invitations/{id}", eve))
    .Concat(Enumerable.Range(0, 6).Select(_ => Invite(eve, "same@test.example", org: log))));
var fine = parallel.Concat(mixed).Count(r => (int)r.Status < 300);
var lost = mixed.Count(r => r.Status == HttpStatusCode.NotFound); // An invitation replaced before it could be cancelled.
Check.That(fine + lost == parallel.Length + mixed.Length && lost <= 1, $"parallel changes: {string.Join(",", parallel.Concat(mixed).Select(r => (int)r.Status))}");
var chain = await Verification();
var last = (await Audit("?limit=1"))[0];
Check.That(chain.GetProperty("valid").GetBoolean() && chain.GetProperty("entries").GetInt64() == all.Count + fine && chain.GetProperty("firstInvalidSequence").ValueKind == JsonValueKind.Null
    && chain.GetProperty("lastSequence").GetInt64() == all.Count + fine && chain.GetProperty("lastHash").GetString() == last.GetProperty("hash").GetString(), $"chain is complete and valid: {chain}");

// Tampering by the owner of the table, who can get past the grants.
async Task Tamper(string name, string sql, long? invalidAt)
{
    await using var connection = new NpgsqlConnection(TestApi.Connection("migrator"));
    await connection.OpenAsync();
    async Task Run(string text)
    {
        await using var command = new NpgsqlCommand($"select set_config('app.tenant_id', '{log}', false); {text}", connection);
        await command.ExecuteNonQueryAsync();
    }
    await Run("create table saved as select * from audit_logs");
    await Run(sql);
    var status = await Verification();
    Check.That(status.GetProperty("valid").GetBoolean() == (invalidAt is null)
        && (invalidAt is null || status.GetProperty("firstInvalidSequence").GetInt64() == invalidAt), $"{name}: {status}");
    await Run("alter table audit_logs disable trigger audit_log_append; delete from audit_logs; insert into audit_logs select * from saved; alter table audit_logs enable trigger audit_log_append; drop table saved");
}
foreach (var (column, value) in new[] { ("action", "'x'"), ("actor_id", "null"), ("actor_type", "'system'"), ("target_id", "null"), ("target_type", "'x'"), ("correlation_id", "'x'"), ("data", "'{\"a\":1}'"), ("created_at", "created_at + interval '1 microsecond'"), ("id", "gen_random_uuid()") })
    await Tamper($"changed {column}", $"update audit_logs set {column} = {value} where chain_seq = 3", 3);
await Tamper("changed entry with a new hash", "update audit_logs set action = 'x' where chain_seq = 3; update audit_logs a set hash = audit_log_hash(a) where chain_seq = 3", 4);
await Tamper("removed entry", "delete from audit_logs where chain_seq = 3", 4);
await Tamper("removed and renumbered", "delete from audit_logs where chain_seq = 1; update audit_logs set chain_seq = -chain_seq; update audit_logs set chain_seq = -chain_seq - 1", 1);
await Tamper("nothing changed", "select 1", null);

// --- Idempotency-Key (P1-05, docs/05-api/01-api-standards.md)
var keys = await NewOrganization(ann, name: "Keys");
var kim = await NewPerson("kim");
await Join(keys, kim, Role.Admin);
Task<Reply> InviteWithKey(Person by, string? key, string email, Role role = Role.Viewer) =>
    api.Send("POST", $"organizations/{keys}/invitations", by, new { email, roleId = roleIds[role] }, idempotencyKey: key);
Task<int> Invitations(string email) => InTenant(keys, db => db.Set<Invitation>().CountAsync(i => i.Email == email));
Task<int> StoredKeys() => InTenant(keys, db => db.Set<protectZ.domain.Common.Idempotency.IdempotencyKey>().CountAsync());

var noKey = await InviteWithKey(ann, "", "k1@test.example");
Is(noKey, HttpStatusCode.BadRequest, "invitation without Idempotency-Key");
Check.That(noKey.Body!.Value.GetProperty("errors").TryGetProperty("Idempotency-Key", out _), $"missing key is named: {noKey.Body}");
foreach (var bad in new[] { new string('k', 256), "has space", "\"\"" })
    Is(await InviteWithKey(ann, bad, "k1@test.example"), HttpStatusCode.BadRequest, $"key {bad[..Math.Min(bad.Length, 12)]} refused");
Check.That(await Invitations("k1@test.example") == 0, "refused keys change nothing");

var key1 = Guid.NewGuid().ToString();
var original = await InviteWithKey(ann, key1, "k1@test.example");
var repeated = await InviteWithKey(ann, key1, "k1@test.example");
Is(original, HttpStatusCode.Created, "first request with a key");
Check.That(repeated.Status == HttpStatusCode.Created && repeated.Body!.Value.ToString() == original.Body!.Value.ToString(), $"repeat gets the same result: {repeated.Body}");
Check.That(original.Header("Idempotent-Replayed") is null && repeated.Header("Idempotent-Replayed") == "true", "only the repeat is marked as replayed");
mail.Refresh();
Check.That(await Invitations("k1@test.example") == 1 && mail.Count("k1@test.example") == 1, "repeat sends no second email and creates no second invitation");
Check.That(await InTenant(keys, db => db.Set<AuditLog>().CountAsync(a => a.Action == "invitation.created")) == 1, "repeat leaves no second audit entry");
Check.That((await InviteWithKey(ann, $"\"{key1}\"", "k1@test.example")).Header("Idempotent-Replayed") == "true", "quoted key is the same key");
Is(await InviteWithKey(ann, key1, "k2@test.example"), HttpStatusCode.Conflict, "same key with another body", "idempotency_key_reused");
var kims = await InviteWithKey(kim, key1, "k1@test.example");
Check.That(kims.Status == HttpStatusCode.Created && kims.Id != original.Id && kims.Header("Idempotent-Replayed") is null, "keys of other users are separate");
Check.That((await api.Send("POST", $"organizations/{acme}/invitations", ann, new { email = "k1@test.example", roleId = roleIds[Role.Viewer] }, idempotencyKey: key1)).Header("Idempotent-Replayed") is null,
    "keys of other organizations are separate");

var failedKey = Guid.NewGuid().ToString();
Is(await api.Send("POST", $"organizations/{keys}/invitations", ann, new { email = "k3@test.example", roleId = none }, idempotencyKey: failedKey), HttpStatusCode.BadRequest, "failing request with a key");
Check.That((await InviteWithKey(ann, failedKey, "k3@test.example")).Status == HttpStatusCode.Created, "a failed request does not use up its key");

var together = Guid.NewGuid().ToString();
var burst = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => InviteWithKey(ann, together, "k4@test.example")));
Check.That(burst.All(r => r.Status == HttpStatusCode.Created) && burst.Select(r => r.Id).Distinct().Count() == 1 && burst.Count(r => r.Header("Idempotent-Replayed") is null) == 1
    && await Invitations("k4@test.example") == 1, $"simultaneous repeats run once: {string.Join(",", burst.Select(r => (int)r.Status))}");

var keyOfViewer = Guid.NewGuid().ToString();
var vic = await NewPerson("vic");
var vicMember = await Join(keys, vic, Role.Admin);
Is(await InviteWithKey(vic, keyOfViewer, "k5@test.example"), HttpStatusCode.Created, "invitation before demotion");
await InTenant(keys, async db =>
{
    var viewerRole = roleIds[Role.Viewer];
    await db.Set<MemberRole>().Where(r => r.MemberId == vicMember).ExecuteUpdateAsync(u => u.SetProperty(r => r.RoleId, viewerRole));
    return 0;
});
Is(await InviteWithKey(vic, keyOfViewer, "k5@test.example"), HttpStatusCode.Forbidden, "repeat after losing the permission is refused", "forbidden");

var keysBefore = await StoredKeys();
// Moving the clock would end the sign-in, whose token is checked against the real time, so the key is aged instead.
await using (var owner = new NpgsqlConnection(TestApi.Connection("migrator")))
{
    await owner.OpenAsync();
    await using var age = new NpgsqlCommand($"select set_config('app.tenant_id', '{keys}', false); update idempotency_keys set expires_at = now() - interval '1 second'", owner);
    await age.ExecuteNonQueryAsync();
}
var renewed = await InviteWithKey(ann, key1, "k1@test.example");
Check.That(renewed.Status == HttpStatusCode.Created && renewed.Id != original.Id && renewed.Header("Idempotent-Replayed") is null, "an expired key can be used again");
Check.That(keysBefore > 1 && await StoredKeys() == 1, $"expired keys of the organization are deleted: {keysBefore} before");
Check.That(await InTenant(acme, db => db.Set<protectZ.domain.Common.Idempotency.IdempotencyKey>().CountAsync()) >= 1, "other organizations keep their keys");
// The emails are encrypted with this run's keys; suites that run later in the same database could not read them.
api.Publish();

// --- Limits per user and organization
await using (var limited = await TestApi.StartAsync(new() { ["RateLimits:PerUserPerMinute"] = "5", ["RateLimits:PerOrganizationPerMinute"] = "7" }))
{
    var (lia, leo, lou) = (await limited.NewPerson("lia"), await limited.NewPerson("leo"), await limited.NewPerson("lou"));
    var shared = await limited.NewOrganization(lia, name: "Shared");
    var other = await limited.NewOrganization(lou, name: "Other");
    await limited.Join(shared, leo, Role.Viewer);
    // lia: 1 request so far (creating the organization). The organization has used none: creating it is not counted.
    for (var i = 0; i < 4; i++) Is(await limited.Send("GET", "members", lia, org: shared), HttpStatusCode.OK, $"lia request {i + 2}");
    var tooMany = await limited.Send("GET", "members", lia, org: shared);
    Is(tooMany, HttpStatusCode.TooManyRequests, "user over the limit", "rate_limited");
    Check.That(int.TryParse(tooMany.Header("Retry-After"), out var wait) && wait is > 0 and <= 60, $"Retry-After for a user: {tooMany.Header("Retry-After")}");
    // Refused by the user limit, so not counted for the organization. lou is not a member: the organization in the header is untrusted and must not count against it.
    for (var i = 0; i < 3; i++) Is(await limited.Send("GET", "members", lou, org: shared), HttpStatusCode.NotFound, $"outsider request {i + 1}");
    Is(await limited.Send("GET", "members", leo, org: shared), HttpStatusCode.OK, "member after outsiders");
    Is(await limited.Send("GET", "members", leo, org: shared), HttpStatusCode.OK, "member after outsiders, again");
    // Shared has now counted 4 (lia) + 2 (leo); one more is allowed, then the organization is refused.
    Is(await limited.Send("GET", "members", leo, org: shared), HttpStatusCode.OK, "last request of the organization");
    var orgLimited = await limited.Send("GET", "members", leo, org: shared);
    Is(orgLimited, HttpStatusCode.TooManyRequests, "organization over the limit", "rate_limited");
    Check.That(orgLimited.Header("Retry-After") is not null, "Retry-After for an organization");
    Is(await limited.Send("GET", "organizations", leo), HttpStatusCode.OK, "requests without the organization still work");
    // lou: creating Other and three refused requests; the next is the fifth.
    Is(await limited.Send("GET", "members", lou, org: other), HttpStatusCode.OK, "outsider's own organization is not affected");
    Is(await limited.Send("GET", "members", lou, org: other), HttpStatusCode.TooManyRequests, "outsider's refused requests count for the outsider", "rate_limited");
}

// --- Counters shared by several API instances. Needs a disposable Redis in PROTECTZ_TEST_REDIS, such as 127.0.0.1:6390.
async Task<List<HttpStatusCode>> OverTwoInstances(string redis)
{
    var settings = new Dictionary<string, string?> { ["RateLimits:PerUserPerMinute"] = "10", ["ConnectionStrings:Redis"] = redis };
    await using var one = await TestApi.StartAsync(settings);
    await using var two = await TestApi.StartAsync(settings);
    var user = await one.NewPerson($"redis-{Guid.NewGuid():N}");
    // Both sign access tokens with their own development key.
    var same = await two.SignIn(user.Id, user.Email, true);
    var answers = new List<HttpStatusCode>();
    for (var i = 0; i < 16; i++) answers.Add((await (i % 2 == 0 ? one.Send("GET", "organizations", user) : two.Send("GET", "organizations", same))).Status);
    return answers;
}
var away = await OverTwoInstances("127.0.0.1:1");
Check.That(away.All(s => s == HttpStatusCode.OK), "without Redis each instance counts for itself: 8 of 10 each");
if (Environment.GetEnvironmentVariable("PROTECTZ_TEST_REDIS") is { Length: > 0 } redisAddress)
{
    var counted = await OverTwoInstances(redisAddress);
    Check.That(counted.Take(10).All(s => s == HttpStatusCode.OK) && counted.Skip(10).All(s => s == HttpStatusCode.TooManyRequests),
        $"with Redis two instances share one limit: {string.Join(",", counted.Select(s => (int)s))}");
}
else Console.WriteLine("Access: shared counters NOT tested, because PROTECTZ_TEST_REDIS is not set");

// --- Limits per user across organizations (review finding R6)
await using (var limited = await TestApi.StartAsync(new() { ["Quotas:OrganizationsPerDay"] = "3", ["Quotas:InvitationsPerHour"] = "4" }))
{
    var (max, moe) = (await limited.NewPerson("max"), await limited.NewPerson("moe"));
    var made = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => limited.Send("POST", "organizations", max, new { name = $"Org {i}", kind = "organization" })));
    Check.That(made.Count(r => r.Status == HttpStatusCode.Created) == 3 && made.Count(r => r.Code == "organization_limit" && r.Header("Retry-After") is not null) == 3,
        $"3 organizations a day, also in parallel: {string.Join(",", made.Select(r => (int)r.Status))}");
    Is(await limited.Send("POST", "organizations", moe, new { name = "Moe", kind = "organization" }), HttpStatusCode.Created, "another user is not affected");
    var own = made.Where(r => r.Status == HttpStatusCode.Created).Select(r => r.Id).ToList();
    var sent = new List<Reply>();
    for (var i = 0; i < 6; i++)
        sent.Add(await limited.Send("POST", $"organizations/{own[i % 3]}/invitations", max, new { email = $"max{i}@test.example", roleId = roleIds[Role.Viewer] }));
    Check.That(sent.Take(4).All(r => r.Status == HttpStatusCode.Created) && sent.Skip(4).All(r => r.Code == "invitation_limit"),
        $"4 invitations an hour over all organizations: {string.Join(",", sent.Select(r => (int)r.Status))}");
    // Access tokens are checked against the real time, so the uses are aged instead of moving the clock.
    await using (var owner = new NpgsqlConnection(TestApi.Connection("migrator")))
    {
        await owner.OpenAsync();
        await new NpgsqlCommand($"update auth_events set occurred_at = occurred_at - interval '24 hours 1 minute' where user_id = '{max.Id}'", owner).ExecuteNonQueryAsync();
    }
    Is(await limited.Send("POST", "organizations", max, new { name = "Next day", kind = "organization" }), HttpStatusCode.Created, "the next day");
    limited.Publish(); // Encrypted with this run's keys.
}

// --- Audit checkpoints outside the database (T09)
{
    var folder = Directory.CreateTempSubdirectory("protectz-audit").FullName;
    var checkpoints = new AuditCheckpoints(api.Services.GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new AuditCheckpointOptions { CheckpointDirectory = folder }), time, NullLogger<AuditCheckpoints>.Instance);
    var noted = await NewOrganization(ann, name: "Noted");
    for (var i = 0; i < 3; i++) await Send("PATCH", $"organizations/{noted}", ann, new { name = $"Noted {i}" });
    string[] Lines() => [.. Directory.GetFiles(folder).SelectMany(File.ReadAllLines)];
    Check.That((await checkpoints.RunOnceAsync(default)).Count == 0 && Lines().Count(l => l.Contains(noted.ToString()) && l.Contains("\"sequence\":4")) == 1, "the last entry of every log is noted");
    var linesBefore = Lines().Length;
    Check.That((await checkpoints.RunOnceAsync(default)).Count == 0 && Lines().Length == linesBefore, "nothing is written without new entries");
    await Send("PATCH", $"organizations/{noted}", ann, new { name = "Noted again" });
    Check.That((await checkpoints.RunOnceAsync(default)).Count == 0 && Lines().Length == linesBefore + 1, "a new entry is noted");
    async Task AsOwner(string sql)
    {
        await using var owner = new NpgsqlConnection(TestApi.Connection("migrator"));
        await owner.OpenAsync();
        await new NpgsqlCommand($"begin; select set_config('app.tenant_id', '{noted}', true); {sql}; commit", owner).ExecuteNonQueryAsync();
    }
    await AsOwner($"delete from audit_logs where organization_id = '{noted}' and chain_seq = 5");
    Check.That((await Send("GET", "audit-logs/verification", ann, org: noted)).Body!.Value.GetProperty("valid").GetBoolean(), "the chain alone does not show that the last entry is gone");
    Check.That((await checkpoints.RunOnceAsync(default)).SequenceEqual([noted]), "the checkpoint does");
    await Send("PATCH", $"organizations/{noted}", ann, new { name = "Written anew" });
    Check.That((await checkpoints.RunOnceAsync(default)).SequenceEqual([noted]), "also after a new entry took its place");
    await File.AppendAllTextAsync(Directory.GetFiles(folder)[0], "{\"at\":");
    Check.That((await checkpoints.RunOnceAsync(default)).SequenceEqual([noted]), "a damaged line does not stop the check");
    Directory.Delete(folder, true);
}

// --- Platform operators (CL-21)
var olga = await NewPerson("olga");
var migrator = TestApi.Connection("migrator");
Check.That((await PlatformOperatorCommand.RunAsync(migrator, "grant", olga.Email, default)).Contains("is now a platform operator", StringComparison.Ordinal), "an operator is granted from the command line");
Check.That((await PlatformOperatorCommand.RunAsync(migrator, "grant", olga.Email, default)).Contains("already", StringComparison.Ordinal), "granting twice changes nothing");
var olgaWithoutMfa = await SignIn(olga.Id, olga.Email, false);
foreach (var e in platformEndpoints)
{
    Is(await Call(e.Endpoint, e.Body, olga, grid), e.Answer, $"{e.Endpoint} as operator");
    Is(await Call(e.Endpoint, e.Body, olgaWithoutMfa, grid), HttpStatusCode.Forbidden, $"{e.Endpoint} as operator without MFA", "mfa_required");
    Is(await Call(e.Endpoint, e.Body, ann, grid), HttpStatusCode.Forbidden, $"{e.Endpoint} as an organization owner", "not_platform_operator");
}
Check.That((await Send("GET", "auth/me", olga)).Body!.Value.GetProperty("platformOperator").GetBoolean()
    && !(await Send("GET", "auth/me", ann)).Body!.Value.GetProperty("platformOperator").GetBoolean(), "the signed-in user shows the operator right");

var gridRow = (await Send("GET", "platform/organizations?search=grid", olga)).Items.Single();
var gridAssets = await InTenant(grid, db => db.Set<protectZ.domain.Modules.Assets.Asset>().CountAsync(a => a.ArchivedAt == null));
Check.That(gridRow.GetProperty("id").GetGuid() == grid && gridRow.GetProperty("members").GetInt64() == everyone.Length + 1
    && gridRow.GetProperty("assets").GetInt64() == gridAssets, $"organizations with member and asset counts: {gridRow}");
Check.That(gridRow.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(["assets", "createdAt", "id", "kind", "members", "name", "slug", "status"]),
    "operators see names and counts, not settings or data");
Check.That((await Send("GET", "platform/organizations?limit=1", olga)).Items.Count == 1, "the organization list pages");
Is(await Send("GET", "platform/organizations?search=%00", olga), HttpStatusCode.BadRequest, "control characters in a search");

var gridViewer = people[(Role.Viewer, true)];
var viewerRow = (await Send("GET", $"platform/users?search={Uri.EscapeDataString(gridViewer.Email)}", olga)).Items.Single();
Check.That(viewerRow.GetProperty("id").GetGuid() == gridViewer.Id && viewerRow.GetProperty("status").GetString() == "active"
    && !viewerRow.GetProperty("platformOperator").GetBoolean() && viewerRow.GetProperty("lastSignInAt").ValueKind == JsonValueKind.String, $"a user as operators see it: {viewerRow}");
Check.That(!viewerRow.EnumerateObject().Any(p => p.Name.Contains("password", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("secret", StringComparison.OrdinalIgnoreCase)), "no secrets in the user list");
// Other suites may have left disabled users in the same database.
Check.That((await Send("GET", "platform/users?status=disabled&limit=100", olga)).Items.All(u => u.GetProperty("status").GetString() == "disabled" && u.GetProperty("id").GetGuid() != gridViewer.Id), "filter by status");
Is(await Send("GET", "platform/users?status=gone", olga), HttpStatusCode.BadRequest, "unknown status");

Task<Reply> Act(string action, Guid user, string reason = "Support ticket 42") => Send("POST", $"platform/users/{user}/{action}", olga, new { reason });
Is(await Act("disable", bob.Id, ""), HttpStatusCode.BadRequest, "an action needs a reason");
Is(await Act("disable", bob.Id, "ab"), HttpStatusCode.BadRequest, "of at least 3 characters");
Is(await Act("disable", Guid.NewGuid()), HttpStatusCode.NotFound, "unknown user");
Is(await Act("disable", bob.Id), HttpStatusCode.NoContent, "disable a user");
Is(await Send("GET", "organizations", bob), HttpStatusCode.Unauthorized, "a disabled user is out at once");
Is(await Act("disable", bob.Id), HttpStatusCode.Conflict, "disable twice", "already_disabled");
Is(await Act("enable", bob.Id), HttpStatusCode.NoContent, "enable the user again");
Is(await Send("GET", "organizations", bob), HttpStatusCode.Unauthorized, "earlier sessions stay ended");
Check.That((await Send("GET", $"platform/users?search={Uri.EscapeDataString(bob.Email)}", olga)).Items.Single().GetProperty("status").GetString() == "active", "and the user is active");
Is(await Act("enable", bob.Id), HttpStatusCode.Conflict, "enable an active user", "not_disabled");
Is(await Act("disable", olga.Id), HttpStatusCode.Conflict, "not oneself", "cannot_change_self");
var oscar = await NewPerson("oscar");
await PlatformOperatorCommand.RunAsync(migrator, "grant", oscar.Email, default);
Is(await Act("disable", oscar.Id), HttpStatusCode.Conflict, "not another operator", "target_is_operator");

await using (var scope = api.Services.CreateAsyncScope())
{
    var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
    await auth.Database.ExecuteSqlAsync($"UPDATE users SET locked_until = now() + interval '10 minutes' WHERE id = {gridViewer.Id}");
    await auth.Database.ExecuteSqlAsync($"INSERT INTO sign_in_failures (id, user_id, client, failures, window_started_at, locked_until) VALUES ({Guid.NewGuid()}, {gridViewer.Id}, '203.0.113.9', 5, now(), now() + interval '10 minutes')");
}
var lockedRow = (await Send("GET", $"platform/users?search={Uri.EscapeDataString(gridViewer.Email)}", olga)).Items.Single();
Check.That(lockedRow.GetProperty("lockedUntil").ValueKind == JsonValueKind.String && lockedRow.GetProperty("lockedAddresses").GetInt32() == 1, "locks are shown");
Is(await Act("unlock", gridViewer.Id), HttpStatusCode.NoContent, "unlock a user");
var unlockedRow = (await Send("GET", $"platform/users?search={Uri.EscapeDataString(gridViewer.Email)}", olga)).Items.Single();
Check.That(unlockedRow.GetProperty("lockedUntil").ValueKind == JsonValueKind.Null && unlockedRow.GetProperty("lockedAddresses").GetInt32() == 0, "and every lock ends");
var verified = (await Send("GET", $"platform/organizations/{grid}/audit-verification", olga)).Body!.Value;
Check.That(verified.GetProperty("valid").GetBoolean() && verified.GetProperty("entries").GetInt64() > 0
    && verified.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(["entries", "firstInvalidSequence", "lastHash", "lastSequence", "valid"]), $"operators can check an audit log, not read it: {verified}");
Is(await Send("GET", $"platform/organizations/{Guid.NewGuid()}/audit-verification", olga), HttpStatusCode.NotFound, "audit check of an unknown organization");

Is(await Act("reset-mfa", bob.Id), HttpStatusCode.Conflict, "reset MFA that is not on", "mfa_not_enabled");
Is(await Act("reset-mfa", oscar.Id), HttpStatusCode.Conflict, "reset MFA of an operator", "target_is_operator");
var lostUser = await NewPerson("lost");
await using (var scope = api.Services.CreateAsyncScope())
{
    var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
    await auth.Database.ExecuteSqlAsync($"INSERT INTO user_mfa_methods (id, user_id, type, secret_enc, confirmed_at) VALUES ({Guid.NewGuid()}, {lostUser.Id}, 'totp', {new byte[] { 1 }}, now())");
    await auth.Database.ExecuteSqlAsync($"INSERT INTO user_recovery_codes (id, user_id, code_hash) VALUES ({Guid.NewGuid()}, {lostUser.Id}, {new byte[] { 2 }})");
}
Is(await Act("reset-mfa", lostUser.Id), HttpStatusCode.NoContent, "reset MFA for a user who lost everything");
Is(await Send("GET", "organizations", lostUser), HttpStatusCode.Unauthorized, "their sessions end");
Check.That(!(await Send("GET", $"platform/users?search={Uri.EscapeDataString(lostUser.Email)}", olga)).Items.Single().GetProperty("mfaEnabled").GetBoolean(), "MFA is off");
Check.That(mail.Last(lostUser.Email).Text.Contains("removed two-step sign-in"), "and they are told");
Is(await Act("end-sessions", gridViewer.Id), HttpStatusCode.NoContent, "end a user's sessions");
Is(await Send("GET", "organizations", gridViewer), HttpStatusCode.Unauthorized, "the user is signed out");

var activity = (await Send("GET", "platform/activity", olga)).Items;
Check.That(activity.Take(5).Select(a => a.GetProperty("action").GetString()).SequenceEqual(["sessions_ended", "mfa_reset", "user_unlocked", "operator_granted", "user_enabled"]),
    $"operator actions are recorded, newest first: {string.Join(", ", activity.Select(a => a.GetProperty("action").GetString()))}");
Check.That(activity[0].GetProperty("actorEmail").GetString() == olga.Email && activity[0].GetProperty("targetEmail").GetString() == gridViewer.Email
    && activity[0].GetProperty("reason").GetString() == "Support ticket 42", "with who, whom and why");
Check.That(activity.Count(a => a.GetProperty("action").GetString() == "user_disabled") == 1, "refused actions are not recorded");

await using (var auth = new NpgsqlConnection(TestApi.Connection("auth")))
{
    await auth.OpenAsync();
    try { await new NpgsqlCommand($"INSERT INTO platform_operators (id, user_id) VALUES (gen_random_uuid(), '{bob.Id}')", auth).ExecuteNonQueryAsync(); Check.That(false, "the API's login cannot make operators"); }
    catch (PostgresException e) { Check.That(e.SqlState == "42501", "the API's login cannot make operators"); }
}
await using (var app = new NpgsqlConnection(TestApi.Connection("app")))
{
    await app.OpenAsync();
    try { await new NpgsqlCommand($"SELECT * FROM platform_organization_usage(ARRAY['{grid}'::uuid])", app).ExecuteNonQueryAsync(); Check.That(false, "only sm_ops may count"); }
    catch (PostgresException e) { Check.That(e.SqlState == "42501", "only sm_ops may count"); }
    foreach (var call in new[] { $"platform_audit_check('{grid}')", $"audit_log_heads(ARRAY['{grid}'::uuid])", $"audit_log_hashes_at(ARRAY['{grid}'::uuid], ARRAY[1::bigint])" })
    {
        try { await new NpgsqlCommand($"SELECT * FROM {call}", app).ExecuteNonQueryAsync(); Check.That(false, $"only sm_ops may call {call}"); }
        catch (PostgresException e) { Check.That(e.SqlState == "42501", $"only sm_ops may call {call}"); }
    }
}
Check.That((await PlatformOperatorCommand.RunAsync(migrator, "revoke", olga.Email, default)).Contains("no longer", StringComparison.Ordinal), "revoke from the command line");
Is(await Send("GET", "platform/users", olga), HttpStatusCode.Forbidden, "revoking takes effect at once", "not_platform_operator");

// --- OpenAPI document. Set PROTECTZ_UPDATE_OPENAPI=1 to accept a change of the contract after review.
var (openApiStatus, openApiText) = await api.Get("/openapi/v1.json");
Check.That(openApiStatus == HttpStatusCode.OK, $"OpenAPI document served: {openApiStatus}");
var openApi = JsonDocument.Parse(openApiText).RootElement;
var paths = openApi.GetProperty("paths");
Check.That(openApi.GetProperty("openapi").GetString()!.StartsWith("3.1", StringComparison.Ordinal), "OpenAPI 3.1");
Check.That(paths.EnumerateObject().Count(p => p.Name.StartsWith("/api/v1/", StringComparison.Ordinal)) == actual.Select(a => a.Name.Split(' ')[1]).Distinct().Count(), "every route is described");
JsonElement Operation(string path, string method) => paths.GetProperty(path).GetProperty(method);
IEnumerable<string> Parameters(JsonElement op) => op.TryGetProperty("parameters", out var ps)
    ? ps.EnumerateArray().Select(p => $"{p.GetProperty("in").GetString()}:{p.GetProperty("name").GetString()}") : [];
var invite = Operation("/api/v1/organizations/{id}/invitations", "post");
Check.That(invite.GetProperty("parameters").EnumerateArray().Any(p => p.GetProperty("name").GetString() == "Idempotency-Key" && p.GetProperty("required").GetBoolean()),
    "invitations need an Idempotency-Key");
Check.That(Parameters(Operation("/api/v1/members", "get")).Contains("header:X-Organization-Id"), "organization header described");
Check.That(!Parameters(Operation("/api/v1/members", "get")).Any(p => p.Contains("organizationId", StringComparison.Ordinal)), "no organizationId query parameter");
Check.That(invite.GetProperty("responses").TryGetProperty("201", out _) && invite.GetProperty("responses").TryGetProperty("default", out _), "invitation responses described");
Check.That(invite.TryGetProperty("security", out _) && !Operation("/api/v1/auth/login", "post").TryGetProperty("security", out _), "sign-in marked where needed");
Check.That(!openApi.TryGetProperty("servers", out var servers) || servers.GetArrayLength() == 0, "no machine-specific servers");
var snapshotPath = Path.Combine(FindRepository(), "docs", "05-api", "openapi-v1.json");
var formatted = JsonSerializer.Serialize(openApi, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).ReplaceLineEndings("\n") + "\n";
if (Environment.GetEnvironmentVariable("PROTECTZ_UPDATE_OPENAPI") == "1") await File.WriteAllTextAsync(snapshotPath, formatted);
Check.That(File.Exists(snapshotPath) && (await File.ReadAllTextAsync(snapshotPath)).ReplaceLineEndings("\n") == formatted,
    "OpenAPI document equals docs/05-api/openapi-v1.json; review the change, then run with PROTECTZ_UPDATE_OPENAPI=1");
static string FindRepository()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "global.json")) && Directory.Exists(Path.Combine(dir.FullName, "docs"))) return dir.FullName;
    throw new InvalidOperationException("Repository root not found.");
}

return Check.Summary("Access");
