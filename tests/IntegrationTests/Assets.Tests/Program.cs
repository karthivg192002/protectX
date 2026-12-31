using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using protectZ.application.Modules.Assets;
using protectZ.domain.Common.Audit;
using protectZ.domain.Modules.Assets;
using protectZ.domain.Modules.Organizations;

// Run through scripts/test-database.sh. TC-ASSET-001, 004; AC-014, AC-017. Roles and other tenants' access are in Access.Tests.
await using var api = await TestApi.StartAsync();
var ann = await api.NewPerson("asset-ann");
var dev = await api.NewPerson("asset-dev", mfa: false);
var org = await api.NewOrganization(ann, name: "Assets");
await api.Join(org, dev, Role.Developer);
var other = await api.NewOrganization(ann, name: "Other");

Task<Reply> Register(string type, string identifier, string name = "Asset", object? more = null, Guid? inOrg = null)
{
    var body = JsonSerializer.SerializeToNode(more ?? new { })!;
    (body["type"], body["identifier"], body["name"]) = (type, identifier, name);
    return api.Send("POST", "assets", dev, body, inOrg ?? org);
}
Task<Reply> Get(Guid id) => api.Send("GET", $"assets/{id}", dev, org: org);
Task<Reply> Patch(Guid id, object body, string? ifMatch, Person? by = null) => api.Send("PATCH", $"assets/{id}", by ?? dev, body, org, ifMatch);
async Task<List<JsonElement>> List(string query = "") => (await api.Send("GET", $"assets?limit=100{query}", dev, org: org)).Items;
async Task<List<JsonElement>> History(Guid id) => (await api.Send("GET", $"assets/{id}/history", dev, org: org)).Items;
static string Tags(Reply r) => string.Join(",", r.Body!.Value.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));

// --- Every type can be registered, filtered and archived (AC-014)
var samples = new Dictionary<string, string>
{
    ["domain"] = "example.com", ["subdomain"] = "shop.example.com", ["ip_address"] = "192.0.2.1", ["website"] = "https://example.com",
    ["web_application"] = "https://app.example.com", ["api"] = "https://api.example.com/v1", ["repository"] = "github.com/acme/shop",
    ["server"] = "web-01", ["cloud_resource"] = "arn:aws:s3:::Bucket", ["container"] = "registry.example.com/shop:1", ["database"] = "db-01:5432/shop",
    ["deployment_environment"] = "production", ["monitored_directory"] = "web-01:/var/www",
};
Check.That(samples.Count == Enum.GetValues<AssetType>().Length, "a sample for every type");
foreach (var (type, identifier) in samples)
{
    var created = await Register(type, identifier, $"My {type}");
    created.Is(HttpStatusCode.Created, $"register {type}");
    Check.That(created.Text("type") == type && created.Text("identifier") == identifier && created.Text("status") == "active"
        && created.Body!.Value.GetProperty("criticality").GetInt32() == 3 && created.ETag == "\"1\""
        && created.Location!.AbsolutePath == $"/api/v1/assets/{created.Id}", $"{type} defaults: {created.Body}");
    (await api.Send("POST", $"assets/{created.Id}/archive", dev, org: org)).Is(HttpStatusCode.NoContent, $"archive {type}");
    var filtered = await List($"&type={type}&status=archived");
    Check.That(filtered.Count == 1 && filtered[0].GetProperty("id").GetGuid() == created.Id && filtered[0].GetProperty("archivedAt").ValueKind == JsonValueKind.String, $"filter {type}");
}
Check.That((await List("&status=active")).Count == 0 && (await List()).Count == 13, "without a status filter archived assets are listed too");

// --- Duplicates (AC-017)
var bucher = await Register("domain", "Bücher.example", "Books", new { tags = new[] { "Prod", " prod ", "web" }, criticality = 5, classification = "restricted" });
Check.That(bucher.Text("identifier") == "xn--bcher-kva.example" && Tags(bucher) == "prod,web", $"canonical form and tags: {bucher.Body}");
var duplicate = await Register("domain", "BÜCHER.example.");
duplicate.Is(HttpStatusCode.Conflict, "same domain written differently", "duplicate_asset");
Check.That(duplicate.Text("detail").Contains("Books"), "the error names the existing asset");
var archivedAgain = await Register("domain", "example.com");
Check.That(archivedAgain.Status == HttpStatusCode.Conflict && archivedAgain.Text("detail").Contains("Restore"), "an archived asset is found and can be restored");
Check.That((await api.Send("POST", "assets", ann, new { type = "domain", identifier = "Bücher.example", name = "x" }, other)).Status == HttpStatusCode.Created, "another organization may register the same domain");
// Several rounds, because the requests do not overlap every time.
for (var round = 0; round < 12; round++)
{
    var race = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Register("domain", i % 2 == 0 ? $"race{round}.example" : $"RACE{round}.example.")));
    Check.That(race.Count(r => r.Status == HttpStatusCode.Created) == 1 && race.Count(r => r.Code == "duplicate_asset") == 7, $"simultaneous registration: {string.Join(",", race.Select(r => (int)r.Status))}");
    var names = Enumerable.Range(0, 12).Select(i => $"t{round}-{i:00}").ToArray();
    var tagRace = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Register("container", $"{round}-{i}", more: new { tags = i % 2 == 0 ? names : [.. names.Reverse()] })));
    Check.That(tagRace.All(r => r.Status == HttpStatusCode.Created && Tags(r) == string.Join(",", names)), $"new tags created at the same time: {string.Join(",", tagRace.Select(r => (int)r.Status))}");
}

// --- Validation
foreach (var (field, body) in new (string, object)[]
{
    ("type", new { type = "planet", name = "x", identifier = "x" }), ("type", new { type = "Domain", name = "x", identifier = "a.com" }),
    ("identifier", new { type = "domain", name = "x", identifier = "https://a.com" }), ("name", new { type = "domain", name = " ", identifier = "a.com" }),
    ("name", new { type = "domain", name = "a\0b", identifier = "a.com" }), ("criticality", new { type = "domain", name = "x", identifier = "a.com", criticality = 6 }),
    ("classification", new { type = "domain", name = "x", identifier = "a.com", classification = "secret" }),
    ("tags", new { type = "domain", name = "x", identifier = "a.com", tags = new[] { "" } }),
    ("tags", new { type = "domain", name = "x", identifier = "a.com", tags = Enumerable.Range(0, 21).Select(i => $"t{i}") }),
})
{
    var reply = await api.Send("POST", "assets", dev, body, org);
    Check.That(reply.Status == HttpStatusCode.BadRequest && reply.Body!.Value.GetProperty("errors").TryGetProperty(field, out _), $"invalid {field}: {reply.Body}");
}
(await api.Send("POST", "assets", dev, new { type = "domain", name = "x", identifier = "a.com", tags = new string?[] { null } }, org)).Is(HttpStatusCode.BadRequest, "null as tag");
(await api.Send("POST", "assets", dev, new { type = "domain", name = "x", identifier = "a.com" })).Is(HttpStatusCode.BadRequest, "organization header missing");

// --- Changes with If-Match, and their history
var id = bucher.Id;
(await Patch(id, new { name = "New" }, null)).Is((HttpStatusCode)428, "If-Match missing", "precondition_required");
foreach (var stale in new[] { "\"2\"", "\"0\"", "1", "W/\"1\"", "\"1\", \"2\"", "\"x\"", "*" })
    (await Patch(id, new { name = "New" }, stale)).Is(HttpStatusCode.PreconditionFailed, $"If-Match {stale}", "precondition_failed");
var changed = await Patch(id, new { name = " Bücherei ", criticality = 4, classification = (string?)null, tags = new[] { "web", "new" } }, bucher.ETag);
Check.That(changed.Status == HttpStatusCode.OK && changed.ETag == "\"2\"" && changed.Text("name") == "Bücherei" && Tags(changed) == "new,web"
    && changed.Body!.Value.GetProperty("classification").ValueKind == JsonValueKind.Null, $"changed: {changed.Body}");
var read = await Get(id);
Check.That(read.ETag == changed.ETag && Tags(read) == "new,web" && read.Text("name") == "Bücherei", "changes are stored");
(await Patch(id, new { name = "Late" }, bucher.ETag)).Is(HttpStatusCode.PreconditionFailed, "stale change");
var same = await Patch(id, new { name = "Bücherei", criticality = 4, tags = new[] { "WEB", "new" } }, "\"2\"");
Check.That(same.Status == HttpStatusCode.OK && same.ETag == "\"2\"", "a change without effect keeps the version");
Check.That((await Patch(id, new { tags = new[] { "web" } }, "\"2\"")).ETag == "\"3\"", "changing only tags gives a new version");
var writers = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Patch(id, new { name = $"Writer {i}" }, "\"3\"", i % 2 == 0 ? ann : dev)));
Check.That(writers.Count(r => r.Status == HttpStatusCode.OK) == 1 && writers.Count(r => r.Status == HttpStatusCode.PreconditionFailed) == 5, "one of several simultaneous changes wins");
foreach (var bad in new object[] { new { tags = new string?[] { null } }, new { identifier = "b.com" }, new { type = "server" }, new { name = " " }, new { criticality = 0 }, new { classification = 1 }, new { classification = "x" }, new { status = "archived" } })
    (await Patch(id, bad, "\"4\"")).Is(HttpStatusCode.BadRequest, $"bad change {JsonSerializer.Serialize(bad)}");

(await api.Send("POST", $"assets/{id}/archive", dev, org: org)).Is(HttpStatusCode.NoContent, "archive");
(await api.Send("POST", $"assets/{id}/archive", dev, org: org)).Is(HttpStatusCode.NoContent, "archive again");
(await Patch(id, new { name = "x" }, "\"5\"")).Is(HttpStatusCode.Conflict, "changing an archived asset", "asset_archived");
(await api.Send("POST", $"assets/{id}/restore", dev, org: org)).Is(HttpStatusCode.NoContent, "restore");
var restored = await Get(id);
Check.That(restored.Text("status") == "active" && restored.Body!.Value.GetProperty("archivedAt").ValueKind == JsonValueKind.Null && restored.ETag == "\"6\"", "restored");

var history = await History(id);
Check.That(history.Select(h => h.GetProperty("action").GetString()).SequenceEqual(["restored", "archived", "updated", "updated", "updated", "registered"]), "history lists every change once, newest first");
var entry = history[4];
Check.That(entry.GetProperty("actorId").GetGuid() == dev.Id && entry.GetProperty("actorName").GetString() == "asset-dev"
    && JsonElement.DeepEquals(entry.GetProperty("changes"), JsonDocument.Parse("""
        {"name":{"from":"Books","to":"Bücherei"},"criticality":{"from":5,"to":4},"classification":{"from":"restricted","to":null},"tags":{"from":["prod","web"],"to":["new","web"]}}
        """).RootElement), $"history shows who changed what: {entry}");
Check.That(history[5].GetProperty("changes").GetProperty("identifier").GetProperty("to").GetString() == "xn--bcher-kva.example", "history starts with the registration");
var counts = await api.InTenant(org, async db => (History: await db.Set<AssetHistory>().CountAsync(), Audit: await db.Set<AuditLog>().CountAsync(a => a.TargetType == "asset")));
Check.That(counts.History == counts.Audit, $"every history entry has an audit entry: {counts}");
var firstPage = await api.Send("GET", $"assets/{id}/history?limit=4", dev, org: org);
Check.That((await api.Send("GET", $"assets/{id}/history?limit=4&cursor={firstPage.Text("nextCursor")}", dev, org: org)).Items.Count == 2, "history pages");

// --- An asset of another organization
var foreign = (await api.Send("GET", "assets", ann, org: other)).Items.Single().GetProperty("id").GetGuid();
(await Get(foreign)).Is(HttpStatusCode.NotFound, "read asset of another organization");
(await Patch(foreign, new { name = "x" }, "\"1\"")).Is(HttpStatusCode.NotFound, "change asset of another organization");
foreach (var action in new[] { "archive", "restore" })
    (await api.Send("POST", $"assets/{foreign}/{action}", dev, org: org)).Is(HttpStatusCode.NotFound, $"{action} asset of another organization");
(await api.Send("GET", $"assets/{foreign}/history", dev, org: org)).Is(HttpStatusCode.NotFound, "history of another organization");

// --- Filters and search
await Register("server", "low-1", "100%_sure", new { criticality = 1, tags = new[] { "Büro" } });
Check.That((await List("&criticality=1")).Count == 1 && (await List($"&tag={Uri.EscapeDataString("BÜRO")}")).Count == 1 && (await List("&tag=t0-00&type=container")).Count == 8, "filter by criticality and tag");
Check.That((await List("&tag=t0-00&type=domain")).Count == 0 && (await List("&tag=unknown")).Count == 0, "filters are combined");
Check.That((await List("&search=SHOP.example")).Count == 1 && (await List("&search=my%20web")).Count == 2, "search in identifier and name");
Check.That((await List($"&search={Uri.EscapeDataString("%_")}")).Count == 1 && (await List($"&search={Uri.EscapeDataString("\\")}")).Count == 0, "search takes % and _ literally");
foreach (var bad in new[] { "type=x", "status=x", "criticality=9", "criticality=x", "tag=", "tag=%00", "search=%00", "limit=0" })
{
    var reply = await api.Send("GET", $"assets?{bad}", dev, org: org);
    if (bad == "tag=") reply.Is(HttpStatusCode.OK, "an empty tag filter is ignored");
    else reply.Is(HttpStatusCode.BadRequest, $"bad filter {bad}");
}
var all = await api.InTenant(org, db => db.Set<Asset>().OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Select(a => a.Id).ToListAsync());
var paged = new List<Guid>();
string? cursor = null;
do
{
    var page = await api.Send("GET", $"assets?limit=20{(cursor is null ? "" : $"&cursor={cursor}")}", dev, org: org);
    paged.AddRange(page.Items.Select(a => a.GetProperty("id").GetGuid()));
    cursor = page.Body!.Value.GetProperty("nextCursor").GetString();
} while (cursor is not null);
Check.That(paged.SequenceEqual(all), "pages give the whole list once");

// --- Tag list and dashboard: every figure is a query of the organization's data (FR-ASSET-006, AC-019)
var empty = await api.NewOrganization(ann, name: "Empty");
var nothing = await api.Send("GET", "dashboard/summary", ann, org: empty);
Check.That(nothing.Status == HttpStatusCode.OK && nothing.Body!.Value.GetProperty("active").GetInt32() == 0 && nothing.Body.Value.GetProperty("archived").GetInt32() == 0
    && nothing.Body.Value.GetProperty("byType").EnumerateArray().All(c => c.GetProperty("count").GetInt32() == 0)
    && nothing.Body.Value.GetProperty("byType").GetArrayLength() == 13 && nothing.Body.Value.GetProperty("byCriticality").GetArrayLength() == 5
    && nothing.Body.Value.GetProperty("byClassification").GetArrayLength() == 5
    && nothing.Body.Value.GetProperty("topTags").GetArrayLength() == 0 && nothing.Body.Value.GetProperty("recentChanges").GetArrayLength() == 0,
    $"an empty organization gets zeros and empty lists: {nothing.Body}");
Check.That((await api.Send("GET", "assets/tags", ann, org: empty)).Items.Count == 0, "an empty organization has no tags");

var gone = await Register("database", "db-archived", "Archived database", new { tags = new[] { "only-archived" }, criticality = 2, classification = "internal" });
(await api.Send("POST", $"assets/{gone.Id}/archive", dev, org: org)).Is(HttpStatusCode.NoContent, "archive for the dashboard");
(await api.Send("POST", "assets", ann, new { type = "server", name = "x", identifier = "foreign-1", tags = new[] { "foreign-only" } }, other)).Is(HttpStatusCode.Created, "asset of another organization");
var summary = (await api.Send("GET", "dashboard/summary", dev, org: org)).Body!.Value;
var expected = await api.InTenant(org, async db => new
{
    Active = await db.Set<Asset>().CountAsync(a => a.Status == AssetStatus.Active),
    Archived = await db.Set<Asset>().CountAsync(a => a.Status == AssetStatus.Archived),
    Types = await db.Set<Asset>().Where(a => a.Status == AssetStatus.Active).GroupBy(a => a.Type).ToDictionaryAsync(g => g.Key, g => g.Count()),
    Criticality = await db.Set<Asset>().Where(a => a.Status == AssetStatus.Active).GroupBy(a => a.Criticality).ToDictionaryAsync(g => g.Key, g => g.Count()),
    Unclassified = await db.Set<Asset>().CountAsync(a => a.Status == AssetStatus.Active && a.Classification == null),
    Restricted = await db.Set<Asset>().CountAsync(a => a.Status == AssetStatus.Active && a.Classification == AssetClassification.Restricted),
    History = await db.Set<AssetHistory>().OrderByDescending(h => h.CreatedAt).ThenByDescending(h => h.Id).Take(10).Select(h => h.Id).ToListAsync(),
});
Check.That(summary.GetProperty("active").GetInt32() == expected.Active && summary.GetProperty("archived").GetInt32() == expected.Archived && expected.Archived > 0,
    $"active and archived match the table: {summary.GetProperty("active")} {summary.GetProperty("archived")} {expected.Active} {expected.Archived}");
Check.That(summary.GetProperty("byType").EnumerateArray().All(c =>
        c.GetProperty("count").GetInt32() == expected.Types.GetValueOrDefault(Enum.GetValues<AssetType>().Single(t => protectZ.application.Common.Persistence.EnumText.ToText(t) == c.GetProperty("value").GetString())))
    && summary.GetProperty("byCriticality").EnumerateArray().All(c => c.GetProperty("count").GetInt32() == expected.Criticality.GetValueOrDefault(c.GetProperty("criticality").GetInt16())),
    $"distributions by type and criticality match: {summary.GetProperty("byType")} {summary.GetProperty("byCriticality")}");
int ClassCount(string? value) => summary.GetProperty("byClassification").EnumerateArray().Single(c => c.GetProperty("value").GetString() == value).GetProperty("count").GetInt32();
Check.That(ClassCount(null) == expected.Unclassified && ClassCount("restricted") == expected.Restricted && ClassCount("internal") == 0,
    "classification counts active assets only, with unclassified as null");
var top = summary.GetProperty("topTags").EnumerateArray().ToList();
Check.That(top.Count == 10 && top.All(t => t.GetProperty("name").GetString()!.StartsWith('t')) && top.All(t => t.GetProperty("assets").GetInt32() == 8)
    && !top.Any(t => t.GetProperty("name").GetString() == "only-archived"), $"top tags leave out archived assets: {summary.GetProperty("topTags")}");
var recent = summary.GetProperty("recentChanges").EnumerateArray().ToList();
Check.That(recent.Select(r => r.GetProperty("id").GetGuid()).SequenceEqual(expected.History) && recent[0].GetProperty("action").GetString() == "archived"
    && recent[0].GetProperty("assetName").GetString() == "Archived database" && recent[0].GetProperty("actorName").GetString() == "asset-dev",
    $"recent changes are the newest history entries: {recent[0]}");

var tagList = (await api.Send("GET", "assets/tags", dev, org: org)).Items;
var storedTags = await api.InTenant(org, db => (from t in db.Set<AssetTag>()
    let n = db.Set<AssetTagMapping>().Count(m => m.TagId == t.Id) where n > 0 select new { t.Name, n }).ToListAsync());
Check.That(tagList.Count == Math.Min(100, storedTags.Count) && tagList.Select(t => t.GetProperty("name").GetString()).SequenceEqual(tagList.Select(t => t.GetProperty("name").GetString()).Order(StringComparer.Ordinal))
    && tagList.All(t => storedTags.Single(s => s.Name == t.GetProperty("name").GetString()).n == t.GetProperty("assets").GetInt32()), "tag list gives names with asset counts, by name");
var found = (await api.Send("GET", $"assets/tags?search={Uri.EscapeDataString(" ARCHIVED ")}", dev, org: org)).Items;
Check.That(found.Count == 1 && found[0].GetProperty("name").GetString() == "only-archived" && found[0].GetProperty("assets").GetInt32() == 1, "tag search ignores case and spaces, and lists tags of archived assets");
Check.That((await api.Send("GET", "assets/tags?search=b%C3%BC", dev, org: org)).Items.Single().GetProperty("name").GetString() == "büro"
    && (await api.Send("GET", "assets/tags?search=%25", dev, org: org)).Items.Count == 0 && (await api.Send("GET", "assets/tags?limit=3", dev, org: org)).Items.Count == 3, "search, literal %, limit");
Check.That((await api.Send("GET", "assets/tags?search=foreign", dev, org: org)).Items.Count == 0 && (await api.Send("GET", "assets/tags", ann, org: other)).Items.Single().GetProperty("name").GetString() == "foreign-only"
    && (await api.Send("GET", "dashboard/summary", ann, org: other)).Body!.Value.GetProperty("active").GetInt32() == 2, "tags and figures of another organization are not counted");
foreach (var bad in new[] { "limit=0", "limit=101", "search=%00", $"search={new string('x', 51)}" })
    (await api.Send("GET", $"assets/tags?{bad}", dev, org: org)).Is(HttpStatusCode.BadRequest, $"bad tag query {bad}");

// --- Tags nobody uses are deleted, and their number is limited (review finding R12)
{
    var tidy = await api.NewOrganization(ann, name: "Tidy");
    Task<Reply> New(string name, params string[] tags) => api.Send("POST", "assets", ann, new { type = "server", name, identifier = name, tags }, tidy);
    Task<List<string>> Stored() => api.InTenant(tidy, db => db.Set<AssetTag>().OrderBy(t => t.Name).Select(t => t.Name).ToListAsync());
    var (one, two) = (await New("one", "shared", "single"), await New("two", "shared"));
    (await api.Send("PATCH", $"assets/{one.Id}", ann, new { tags = Array.Empty<string>() }, tidy, one.ETag)).Is(HttpStatusCode.OK, "remove tags");
    Check.That((await Stored()).SequenceEqual(["shared"]), "a tag without assets is deleted, one in use stays");
    // The same tag is taken away from one asset and given to others at the same moment.
    for (var round = 0; round < 5; round++)
    {
        var current = await api.Send("GET", $"assets/{two.Id}", ann, org: tidy);
        var race = await Task.WhenAll(new[] { api.Send("PATCH", $"assets/{two.Id}", ann, new { tags = new[] { $"other-{round}" } }, tidy, current.ETag) }
            .Concat(Enumerable.Range(0, 4).Select(i => New($"race-{round}-{i}", round == 0 ? "shared" : $"other-{round - 1}"))));
        Check.That(race.All(r => (int)r.Status < 300), $"tag removed and used at the same time: {string.Join(",", race.Select(r => (int)r.Status))}");
    }
    await api.InTenant(tidy, async db =>
    {
        db.AddRange(Enumerable.Range(0, AssetService.MaxDistinctTags).Select(i => new AssetTag { OrganizationId = tidy, Name = $"many-{i}" }));
        return await db.SaveChangesAsync();
    });
    (await New("over", "one-too-many")).Is(HttpStatusCode.BadRequest, "too many different tags");
    (await New("without")).Is(HttpStatusCode.Created, "assets without tags are not affected");
}

// --- 10,000 assets (NFR-SCALE-001). The time limit is generous, because the test computer does other things too.
{
    var large = await api.NewOrganization(ann, name: "Large");
    await api.InTenant(large, async db =>
    {
        await db.Database.ExecuteSqlAsync($"insert into asset_tags (id, organization_id, name) select uuidv7(), {large}, 'tag-' || i from generate_series(0, 199) i");
        await db.Database.ExecuteSqlAsync($"""
            insert into assets (id, organization_id, type, name, canonical_key, criticality, status, version, created_at)
            select uuidv7(), {large}, (array['server','domain','repository','database'])[1 + i % 4], 'Asset ' || i, 'large-' || i, 1 + i % 5, 'active', 1, now() - i * interval '1 minute'
            from generate_series(1, 10000) i
            """);
        return await db.Database.ExecuteSqlAsync($"""
            insert into asset_tag_mappings (id, organization_id, asset_id, tag_id)
            select uuidv7(), {large}, a.id, t.id from (select id, row_number() over (order by id) n from assets where organization_id = {large}) a
            join (select id, row_number() over (order by id) n from asset_tags where organization_id = {large}) t on t.n = 1 + a.n % 200
            """);
    });
    async Task<Reply> Timed(string name, Func<Task<Reply>> call)
    {
        await call(); // Plans and connections.
        var times = new List<double>();
        Reply reply = null!;
        for (var i = 0; i < 10; i++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            reply = await call();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }
        var median = times.Order().ElementAt(5);
        Console.WriteLine($"10,000 assets, {name}: median {median:F0} ms, slowest {times.Max():F0} ms");
        Check.That((int)reply.Status < 300 && median < 500, $"{name} with 10,000 assets: {(int)reply.Status}, {median:F0} ms");
        return reply;
    }
    await Timed("first page", () => api.Send("GET", "assets?limit=100", ann, org: large));
    await Timed("filter", () => api.Send("GET", "assets?limit=100&type=server&criticality=3&tag=tag-7", ann, org: large));
    await Timed("search", () => api.Send("GET", "assets?limit=100&search=et%2099", ann, org: large));
    await Timed("tags", () => api.Send("GET", "assets/tags?limit=100", ann, org: large));
    var figures = await Timed("dashboard", () => api.Send("GET", "dashboard/summary", ann, org: large));
    Check.That(figures.Body!.Value.GetProperty("active").GetInt32() == 10_000, "every asset is counted");
    var number = 0;
    await Timed("register", () => api.Send("POST", "assets", ann, new { type = "server", name = "New", identifier = $"new-{number++}", tags = new[] { "tag-7" } }, large));
    var (seen, position) = (new HashSet<Guid>(), (string?)null);
    do
    {
        var page = await api.Send("GET", $"assets?limit=100{(position is null ? "" : $"&cursor={position}")}", ann, org: large);
        foreach (var item in page.Items) seen.Add(item.GetProperty("id").GetGuid());
        position = page.Body!.Value.GetProperty("nextCursor").GetString();
    } while (position is not null);
    Check.That(seen.Count == 10_000 + number, $"paging reaches every asset once: {seen.Count}");
}

return Check.Summary("Assets");
