using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using protectZ.agent;
using protectZ.application.Common.Messaging;
using protectZ.application.Modules.FileIntegrity;
using protectZ.application.Modules.FileIntegrity.Contracts;
using protectZ.application.Modules.Notifications;
using protectZ.domain.Common.Audit;
using protectZ.domain.Modules.FileIntegrity;
using protectZ.domain.Modules.Notifications;
using protectZ.domain.Modules.Organizations;
using DirectoryReport = protectZ.agent.DirectoryReport;

// Run through scripts/test-database.sh. TC-FILE-001 to 007, TC-MON-002, TC-NOTIF-001. The real agent runs in this process.

// --- Classification rules (AC-040), without a database
{
    static FileState S(string content, string mode = "0644") => new(SHA256.HashData(Encoding.UTF8.GetBytes(content)), mode, "0:0");
    void Is(ChangeClassification classification, string reason, bool baseline, FileState? expected, FileState? before, FileState? after, string path) =>
        Check.That(ChangeClassifier.Classify(baseline, expected, before, after, path) == (classification, reason),
            $"{path}: {ChangeClassifier.Classify(baseline, expected, before, after, path)}, not {reason}");
    var (a, b) = (S("a"), S("b"));
    Is(ChangeClassification.Approved, "as_expected", true, b, a, b, "index.php");
    Is(ChangeClassification.Approved, "as_expected", true, null, a, null, "gone.php");
    Is(ChangeClassification.Unexpected, "not_expected", true, a, a, b, "index.php"); // The hash alone is never suspicious, even for a script.
    Is(ChangeClassification.Unexpected, "not_expected", true, a, a, b, "tool.exe");
    Is(ChangeClassification.Unexpected, "no_baseline", false, null, a, b, "index.html");
    Is(ChangeClassification.Unexpected, "expected_file_missing", true, a, a, null, "index.php");
    Is(ChangeClassification.Unexpected, "not_expected", true, null, null, a, "readme.txt");
    Is(ChangeClassification.Suspicious, "new_executable", true, null, null, a, "uploads/x.PHP");
    Is(ChangeClassification.Suspicious, "new_executable", false, null, null, a, "a.sh");
    Is(ChangeClassification.Suspicious, "hidden_script", true, null, null, a, "uploads/photo.jpg.php");
    Is(ChangeClassification.Suspicious, "became_executable", true, a, a, S("a", "0755"), "data.bin");
    Is(ChangeClassification.Suspicious, "became_executable", true, null, null, S("a", "4755"), "helper");
    Is(ChangeClassification.Unexpected, "not_expected", true, a, S("a", "0755"), S("b", "0755"), "run");
    Is(ChangeClassification.Unexpected, "not_expected", true, a, S("a", "acl-01234567"), S("a", "acl-89abcdef"), "file.txt");
    foreach (var (pattern, path, match) in new[]
    {
        ("logs/**", "logs/a/b.txt", true), ("logs/**", "mylogs/a", false), ("**/*.log", "a.log", true), ("**/*.log", "x/y/a.log", true), ("*.log", "x/a.log", false),
        ("a?c", "abc", true), ("a?c", "a/c", false), ("a.c", "abc", false), ("[x]", "[x]", true), ("**", "any/thing", true),
    }) Check.That(PathPattern.MatchesAny([pattern], path) == match, $"pattern {pattern} and {path}");
    var slow = System.Diagnostics.Stopwatch.StartNew();
    PathPattern.MatchesAny([string.Concat(Enumerable.Repeat("**a", 60))], new string('a', 2000) + "b");
    Check.That(slow.ElapsedMilliseconds < 2000, "a pattern cannot make matching slow");
}

// --- The queue of the agent (AC-036)
{
    var folder = Directory.CreateTempSubdirectory("protectz-queue").FullName;
    FileEvent E(string path) => new(0, Guid.Empty, "file", path, null, 1, null, null, null, DateTimeOffset.UtcNow);
    using (var queue = new EventBacklog(folder, 100))
    {
        Check.That(queue.Add([E("secret-name-1"), E("two"), E("three")]) && queue.Peek(10).Select(e => e.Sequence).SequenceEqual([1L, 2, 3]), "events are numbered");
        queue.Confirm(1);
    }
    Check.That(!Encoding.UTF8.GetString(await File.ReadAllBytesAsync(Path.Combine(folder, "queue"))).Contains("secret-name"), "paths are encrypted on the disk");
    using (var queue = new EventBacklog(folder, 100))
    {
        Check.That(queue.Peek(10).Select(e => e.Path).SequenceEqual(["two", "three"]) && !queue.Overflowed, "unconfirmed events survive a restart");
        queue.Confirm(3);
        queue.Add([E("four")]);
        Check.That(queue.Peek(1)[0].Sequence == 4, "numbers go on");
        Check.That(!queue.Add([.. Enumerable.Range(0, 100).Select(i => E($"{i}"))]) && queue.Overflowed && queue.Count == 1, "a full queue refuses and says so");
        queue.ClearOverflow();
        queue.Add([E("five")]);
    }
    await using (var file = new FileStream(Path.Combine(folder, "queue"), FileMode.Open)) file.SetLength(file.Length - 5);
    using (var queue = new EventBacklog(folder, 100)) Check.That(queue.Peek(10).Select(e => e.Path).SequenceEqual(["four"]) && queue.Overflowed, "a damaged end is cut off and leads to a full comparison");
    // Large enough to be written anew while events still wait.
    using (var queue = new EventBacklog(folder, 100_000))
    {
        var start = queue.Peek(1)[0].Sequence;
        queue.Add([.. Enumerable.Range(0, 20_000).Select(i => E($"{new string('p', 400)}-{i}"))]);
        var size = new FileInfo(Path.Combine(folder, "queue")).Length;
        for (var through = start + 1000; queue.Peek(1) is [var first] && first.Sequence < 19_000; through += 1000) queue.Confirm(through);
        Check.That(new FileInfo(Path.Combine(folder, "queue")).Length < size / 2, "the file shrinks while events wait");
        Check.That(queue.Peek(500, 10_000).Count is > 0 and < 10, "a request is limited by size");
    }
    using (var queue = new EventBacklog(folder, 100_000)) Check.That(queue.Count is > 0 and < 1100 && queue.Peek(int.MaxValue)[^1].Path!.EndsWith("-19999", StringComparison.Ordinal), "and is complete afterwards");
    Directory.Delete(folder, true);
}

await using var api = await TestApi.StartAsync();
var services = api.Services;
var ann = await api.NewPerson("fi-ann");
var vic = await api.NewPerson("fi-vic", mfa: false);
var bob = await api.NewPerson("fi-bob");
var org = await api.NewOrganization(ann, name: "Files");
var other = await api.NewOrganization(bob, name: "Other");
await api.Join(org, vic, Role.Viewer);
Task<Reply> Send(string method, string path, object? body = null, Person? by = null, Guid? inOrg = null) => api.Send(method, path, by ?? ann, body, inOrg ?? org);
async Task<Guid> NewServer(string name, Guid? inOrg = null, Person? by = null) => (await Send("POST", "assets", new { type = "server", name, identifier = name }, by, inOrg)).Id;
async Task<string> NewToken(Guid asset) => (await Send("POST", "agents/enrollment-tokens", new { assetId = asset })).Text("token");
ProtectZClient NewClient(DeviceIdentity? identity = null) => new(ProtectZClient.CreateHttp(), new Uri(api.Url), identity ?? DeviceIdentity.Create(DateTimeOffset.UtcNow));
Task<DeviceIdentity> Enrol(ProtectZClient client, string token) => client.EnrolAsync(token, "host-1", "0.1.0", new string('a', 64), default);
HeartbeatReport Beat(string hash = "a", Guid? done = null, params DirectoryReport[] directories) => new("0.1.0", new string(hash[0], 64), 0, 0, done, directories);
async Task<string?> Refusal(Func<Task> call)
{
    try { await call(); return null; }
    catch (Exception e) when (e is AgentRefusedException or HttpRequestException) { return e.GetType().Name + ": " + e.Message; }
}
Task<List<string>> AuditActions() => api.InTenant(org, db => db.Set<AuditLog>().OrderBy(a => a.ChainSeq).Select(a => a.Action).ToListAsync());
async Task Until(Func<Task<bool>> condition, string name, int seconds = 30)
{
    for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; await Task.Delay(200))
    {
        api.Publish();
        if (await condition()) { Check.That(true, name); return; }
    }
    Check.That(false, $"{name}: not within {seconds} s");
}

// --- Enrolment and identity (AC-034)
var server = await NewServer("web-01");
var domain = (await Send("POST", "assets", new { type = "domain", name = "d", identifier = "files.example" })).Id;
(await Send("POST", "agents/enrollment-tokens", new { assetId = domain })).Is(HttpStatusCode.BadRequest, "a token needs a server");
var foreign = await NewServer("foreign-server", other, bob);
(await Send("POST", "agents/enrollment-tokens", new { assetId = foreign })).Is(HttpStatusCode.BadRequest, "not a server of another organization");
var replacedToken = await NewToken(server);
var token = await NewToken(server);
Check.That(await Refusal(() => Enrol(NewClient(), replacedToken)) is not null, "a newer token replaces the earlier one");
var racers = Enumerable.Range(0, 4).Select(_ => NewClient()).ToList();
var race = await Task.WhenAll(racers.Select(async c => await Refusal(() => Enrol(c, token))));
Check.That(race.Count(r => r is null) == 1, $"a token works once, also in parallel: {string.Join(" | ", race)}");
var one = racers[Array.IndexOf(race, null)];
Check.That(await Refusal(() => Enrol(NewClient(), token)) is { } reused && reused.Contains("token"), "and not again");
Check.That(await Refusal(() => Enrol(NewClient(), $"{Guid.NewGuid():N}.x")) is not null && await Refusal(() => Enrol(NewClient(), "x")) is not null, "unknown tokens");
var expiring = await NewToken(await NewServer("web-expired"));
await api.InTenant(org, db => db.Set<AgentEnrollmentToken>().Where(t => t.UsedAt == null).ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, DateTimeOffset.UtcNow.AddSeconds(-1))));
Check.That(await Refusal(() => Enrol(NewClient(), expiring)) is not null, "an expired token");
Check.That(await api.InTenant(org, async db => (await db.Set<AgentEnrollmentToken>().Select(t => t.TokenHash).ToListAsync()).All(h => h.Length == 32)), "only the hash of a token is stored");

Check.That((await one.HeartbeatAsync(Beat(), default)).ConfigVersion == 1, "the agent reports");
var agentId = one.Identity.AgentId;
using (var stranger = NewClient(DeviceIdentity.Create(DateTimeOffset.UtcNow).For(org, agentId)))
    Check.That(await Refusal(() => stranger.HeartbeatAsync(Beat(), default)) is { } s && s.StartsWith("AgentRefused", StringComparison.Ordinal), "another key is refused");
using (var elsewhere = NewClient(one.Identity.For(other, agentId)))
    Check.That(await Refusal(() => elsewhere.HeartbeatAsync(Beat(), default)) is not null, "the agent of another organization is not found");

// Requests by hand, for what a correct agent never does.
using var raw = new HttpClient { BaseAddress = new Uri(api.Url) };
async Task<(HttpStatusCode Status, string Body)> Raw(string name, string body, long time, DeviceIdentity identity, string? sentBody = null)
{
    var text = $"POST\n/api/agent/v1/{name}\n{time.ToString(CultureInfo.InvariantCulture)}\n{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)))}";
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/agent/v1/{name}") { Content = new StringContent(sentBody ?? body, Encoding.UTF8, "application/json") };
    request.Headers.Add("X-Agent-Organization", identity.OrganizationId.ToString());
    request.Headers.Add("X-Agent-Id", identity.AgentId.ToString());
    request.Headers.Add("X-Agent-Time", time.ToString(CultureInfo.InvariantCulture));
    request.Headers.Add("X-Agent-Signature", Convert.ToBase64String(identity.Key.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256)));
    using var response = await raw.SendAsync(request);
    return (response.StatusCode, await response.Content.ReadAsStringAsync());
}
long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
var beatBody = JsonSerializer.Serialize(Beat(), JsonSerializerOptions.Web);
var sentAt = Now() + 1000;
Check.That((await Raw("heartbeat", beatBody, sentAt, one.Identity)).Status == HttpStatusCode.OK, "a request signed by hand");
var replay = await Raw("heartbeat", beatBody, sentAt, one.Identity);
Check.That(replay.Status == HttpStatusCode.Unauthorized && replay.Body.Contains("agent_request_repeated"), $"a copied request is refused: {replay}");
await Raw("heartbeat", beatBody, sentAt, one.Identity);
Check.That((await AuditActions()).Count(a => a == "agent.request_repeated") == 1, "and recorded, once an hour");
Check.That((await Raw("heartbeat", beatBody, sentAt + 1, one.Identity, beatBody.Replace("0.1.0", "9.9.9"))).Body.Contains("agent_refused"), "a changed body is refused");
Check.That((await Raw("heartbeat", beatBody, Now() - 6 * 60_000, one.Identity)).Body.Contains("agent_clock"), "an old request is refused");
Check.That((await raw.PostAsync("/api/agent/v1/heartbeat", new StringContent(beatBody, Encoding.UTF8, "application/json"))).StatusCode == HttpStatusCode.Unauthorized, "an unsigned request is refused");
await Task.Delay(1100); // The requests by hand were a second ahead.

// Renewal: the new key works, the old one stays valid for a day, in case the answer was lost.
var before = one.Identity;
DeviceIdentity? saved = null;
await one.RenewAsync(DateTimeOffset.UtcNow, next => saved = next, default);
Check.That(saved == one.Identity && !saved!.Certificate.SequenceEqual(before.Certificate), "the certificate is renewed and saved first");
Check.That((await one.HeartbeatAsync(Beat(), default)).ConfigVersion == 1, "the new certificate works");
Check.That((await Raw("heartbeat", beatBody, Now() + 50, before)).Status == HttpStatusCode.OK, "the old one still does for a day");
await Task.Delay(100);
await api.InTenant(org, db => db.Set<AgentCertificate>().Where(c => c.RevokedAt != null).ExecuteUpdateAsync(s => s.SetProperty(c => c.RevokedAt, DateTimeOffset.UtcNow)));
Check.That((await Raw("heartbeat", beatBody, Now() + 50, before)).Status == HttpStatusCode.Unauthorized, "and then not any more");
await Task.Delay(100);

// --- Directories
(await Send("POST", "integrity/directories", new { agentId, path = "relative/path" })).Is(HttpStatusCode.BadRequest, "a relative path");
(await Send("POST", "integrity/directories", new { agentId, path = OperatingSystem.IsWindows() ? @"C:\a\..\b" : "/a/../b" })).Is(HttpStatusCode.BadRequest, "a path with ..");
(await Send("POST", "integrity/directories", new { agentId, path = OperatingSystem.IsWindows() ? @"C:\" : "/" })).Is(HttpStatusCode.BadRequest, "the whole disk");
var root = Directory.CreateTempSubdirectory("protectz-files").FullName;
var site = Path.Combine(root, "site");
Directory.CreateDirectory(Path.Combine(site, "logs"));
Directory.CreateDirectory(Path.Combine(site, "cache"));
await File.WriteAllTextAsync(Path.Combine(site, "index.php"), "<?php echo 1;");
await File.WriteAllTextAsync(Path.Combine(site, "style.css"), "body {}");
await File.WriteAllTextAsync(Path.Combine(site, "logs", "app.log"), "start");
await File.WriteAllTextAsync(Path.Combine(site, "cache", "x.tmp"), "x");
var added = await Send("POST", "integrity/directories", new { agentId, path = site, exclude = new[] { "cache/**" }, changing = new[] { "logs/**" } });
added.Is(HttpStatusCode.OK, "add a directory");
var siteId = added.Id;
(await Send("POST", "integrity/directories", new { agentId, path = site + Path.DirectorySeparatorChar })).Is(HttpStatusCode.Conflict, "the same directory again", "duplicate_directory");
var outside = Directory.CreateTempSubdirectory("protectz-outside").FullName;
var outsideId = (await Send("POST", "integrity/directories", new { agentId, path = outside })).Id;
(await Send("POST", $"integrity/directories/{siteId}/baselines", new { reason = "too early" })).Is(HttpStatusCode.Conflict, "no baseline before the first comparison", "directory_not_read");

// --- The real agent (AC-035, 036, 037)
var data = Directory.CreateTempSubdirectory("protectz-agent").FullName;
one.Identity.Save(data);
var options = new AgentOptions
{
    Server = new Uri(api.Url), AllowedRoots = [root], DataDirectory = data, HeartbeatInterval = TimeSpan.FromMilliseconds(500),
    CompareInterval = TimeSpan.FromHours(1), Quiet = TimeSpan.FromMilliseconds(300),
};
async Task<Func<Task>> StartAgent(AgentOptions? changed = null)
{
    var settings = changed ?? options;
    var client = new ProtectZClient(ProtectZClient.CreateHttp(), settings.Server, DeviceIdentity.Load(settings.DataDirectory)!);
    var queue = new EventBacklog(settings.DataDirectory, settings.MaxQueuedEvents);
    var worker = new AgentWorker(settings, client, queue, NullLogger<AgentWorker>.Instance);
    await worker.StartAsync(default);
    return async () => { await worker.StopAsync(default); worker.Dispose(); queue.Dispose(); client.Dispose(); };
}
async Task<JsonElement> DirectoryNow(Guid id) => (await Send("GET", $"agents/{agentId}")).Body!.Value.GetProperty("directories").EnumerateArray().Single(d => d.GetProperty("id").GetGuid() == id);
async Task<List<JsonElement>> Changes(string query = "") => (await Send("GET", $"integrity/changes?limit=100&directoryId={siteId}{query}")).Items;
static string Row(JsonElement c) => $"{c.GetProperty("path").GetString()} {c.GetProperty("changeType").GetString()} {c.GetProperty("classification").GetString()} {c.GetProperty("reason").GetString()}";
async Task<bool> HasChange(string row) => (await Changes()).Any(c => Row(c) == row);

var stopAgent = await StartAgent();
await Until(async () => (await DirectoryNow(siteId)).GetProperty("firstScanAt").ValueKind == JsonValueKind.String, "the first comparison arrives");
await Until(async () => (await DirectoryNow(outsideId)).GetProperty("status").GetString() == "refused", "a directory outside the local list is refused by the agent");
Check.That((await DirectoryNow(siteId)).GetProperty("status").GetString() == "monitoring" && (await Changes()).Count == 0, "the first comparison only collects");
var known = await api.InTenant(org, db => db.Set<MonitoredFile>().Where(f => f.DirectoryId == siteId).OrderBy(f => f.Path).Select(f => f.Path).ToListAsync());
Check.That(known.SequenceEqual(["index.php", "logs/app.log", "style.css"]), $"files without the excluded ones: {string.Join(", ", known)}");
Check.That(await api.InTenant(org, db => db.Set<MonitoredFile>().Where(f => f.Path == "style.css").Select(f => f.Sha256).SingleAsync()) is { } hash
    && hash.SequenceEqual(SHA256.HashData("body {}"u8)), "with the right hash");

(await Send("POST", $"integrity/directories/{siteId}/baselines", new { reason = "x" })).Is(HttpStatusCode.BadRequest, "a baseline needs a reason");
var baseline = await Send("POST", $"integrity/directories/{siteId}/baselines", new { reason = "Release 1.0" });
Check.That(baseline.Status == HttpStatusCode.OK && baseline.Body!.Value.GetProperty("version").GetInt32() == 1 && baseline.Body.Value.GetProperty("files").GetInt32() == 3
    && baseline.Text("approvedByName") == "fi-ann", $"approve a baseline (AC-039): {baseline.Body}");

int Alerts(Person p) => api.InTenant(org, db => db.Set<Notification>().CountAsync(n => n.UserId == p.Id && n.Kind == "integrity.changes")).GetAwaiter().GetResult();
var mailsBefore = api.Mail.Count(ann.Email);
await File.WriteAllTextAsync(Path.Combine(site, "index.php"), "<?php echo 2;");
await Until(() => HasChange("index.php modified unexpected not_expected"), "a changed file is unexpected");
await Until(() => Task.FromResult(Alerts(ann) == 1), "one alert (AC-059)");
Check.That(api.Mail.Count(ann.Email) == mailsBefore + 1 && !api.Mail.Last(ann.Email).Text.Contains("index.php") && api.Mail.Last(ann.Email).Text.Contains("https://app.example.test/notifications"), "one email with a link and without the path");
Check.That(Alerts(vic) == 0, "a Viewer gets no alert unless they ask for it");

await File.AppendAllTextAsync(Path.Combine(site, "logs", "app.log"), "more");
await Until(() => HasChange("logs/app.log modified unexpected not_expected"), "a changing path is listed");
Check.That((await Changes()).First(c => c.GetProperty("path").GetString() == "logs/app.log").GetProperty("changingPath").GetBoolean() && Alerts(ann) == 1, "without an alert");
await File.WriteAllTextAsync(Path.Combine(site, "logs", "shell.php"), "<?php system($_GET['c']);");
await Until(() => HasChange("logs/shell.php created suspicious new_executable"), "a new script is suspicious, also in a changing path");
await Until(() => Task.FromResult(Alerts(ann) == 2), "and raises an alert");
await File.WriteAllTextAsync(Path.Combine(site, "cache", "y.php"), "x");
File.Delete(Path.Combine(site, "style.css"));
await Until(() => HasChange("style.css deleted unexpected expected_file_missing"), "a deleted file");
Directory.CreateDirectory(Path.Combine(root, "prepared", "deep"));
await File.WriteAllTextAsync(Path.Combine(root, "prepared", "deep", "moved.txt"), "moved");
Directory.Move(Path.Combine(root, "prepared"), Path.Combine(site, "moved-in"));
await Until(() => HasChange("moved-in/deep/moved.txt created unexpected not_expected"), "files of a folder that was moved here");
Directory.Move(Path.Combine(site, "moved-in"), Path.Combine(root, "moved-out"));
await Until(() => HasChange("moved-in/deep/moved.txt deleted approved as_expected"), "and moved away again: as expected");
if (!OperatingSystem.IsWindows())
{
    File.SetUnixFileMode(Path.Combine(site, "logs", "app.log"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    await Until(() => HasChange("logs/app.log metadata suspicious became_executable"), "a file that becomes executable (AC-035)");
    File.CreateSymbolicLink(Path.Combine(site, "link"), "/etc/shadow");
    await Until(() => HasChange("link created unexpected not_expected"), "a link is recorded and not followed");
}
else
{
    var info = new FileInfo(Path.Combine(site, "index.php"));
    var rights = info.GetAccessControl();
    rights.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.WorldSid, null),
        System.Security.AccessControl.FileSystemRights.Read, System.Security.AccessControl.AccessControlType.Allow));
    info.SetAccessControl(rights);
    await Until(() => HasChange("index.php metadata unexpected not_expected"), "changed rights (AC-035)");
}
Check.That(!(await Changes()).Any(c => c.GetProperty("path").GetString()!.StartsWith("cache/", StringComparison.Ordinal)), "excluded files are never reported");

// Offline: changes wait, and arrive in order after the connection is back; also what happened while the agent was stopped.
await stopAgent();
await File.WriteAllTextAsync(Path.Combine(site, "while-stopped.txt"), "1");
var stopOffline = await StartAgent(options with { Server = new Uri("http://127.0.0.1:1") });
await Task.Delay(1500);
await File.WriteAllTextAsync(Path.Combine(site, "while-offline.txt"), "1");
await Task.Delay(2000);
await stopOffline();
Check.That(!await HasChange("while-offline.txt created unexpected not_expected"), "nothing arrives without a connection");
stopAgent = await StartAgent();
await Until(() => HasChange("while-offline.txt created unexpected not_expected"), "events from an offline time arrive (AC-036)");
await Until(() => HasChange("while-stopped.txt created unexpected not_expected"), "a change while the agent was stopped is found by the comparison (AC-037)");
Check.That((await Changes()).Count(c => c.GetProperty("path").GetString() == "while-offline.txt") == 1, "each once");

// --- Decisions (AC-039)
async Task<JsonElement> Newest(string path) => (await Changes()).First(c => c.GetProperty("path").GetString() == path);
var css = (await Newest("style.css")).GetProperty("id").GetGuid();
(await Send("POST", $"integrity/changes/{css}/approve", new { reason = "Not needed" }, vic)).Is(HttpStatusCode.Forbidden, "a Viewer cannot approve", "forbidden");
(await Send("POST", $"integrity/changes/{css}/approve", new { reason = "Not mine" }, bob, other)).Is(HttpStatusCode.NotFound, "nor someone from another organization");
var approved = await Send("POST", $"integrity/changes/{css}/approve", new { reason = "Not needed any more" });
Check.That(approved.Text("classification") == "approved" && approved.Text("decidedByName") == "fi-ann" && approved.Text("decisionNote") == "Not needed any more", $"approve a deletion: {approved.Body}");
(await Send("POST", $"integrity/changes/{css}/approve", new { reason = "again" })).Is(HttpStatusCode.Conflict, "approve twice", "already_approved");
(await Send("POST", $"integrity/changes/{css}/confirm-malicious", new { reason = "changed my mind" })).Is(HttpStatusCode.Conflict, "an approved state cannot be malicious", "already_approved");
var alertsBefore = Alerts(ann);
await File.WriteAllTextAsync(Path.Combine(site, "style.css"), "body {}");
await Until(() => HasChange("style.css created unexpected not_expected"), "the file of the baseline is not expected after its deletion was approved");
(await Send("POST", $"integrity/changes/{css}/approve", new { reason = "old" })).Is(HttpStatusCode.Conflict, "an approved change stays approved");
var shell = (await Newest("logs/shell.php")).GetProperty("id").GetGuid();
Check.That((await Send("POST", $"integrity/changes/{shell}/confirm-malicious", new { reason = "Web shell" })).Text("classification") == "confirmed_malicious", "confirm that a file is malicious");

await File.WriteAllTextAsync(Path.Combine(site, "index.php"), "<?php echo 3;");
await Until(async () => (await Changes("&search=index.php")).Count(c => c.GetProperty("changeType").GetString() == "modified") == 2, "a second change of the same file");
var indexChanges = (await Changes("&search=index.php")).ToList();
(await Send("POST", $"integrity/changes/{indexChanges[^1].GetProperty("id").GetGuid()}/approve", new { reason = "the older one" })).Is(HttpStatusCode.Conflict, "only the newest change can be approved", "change_superseded");
(await Send("POST", $"integrity/changes/{indexChanges[0].GetProperty("id").GetGuid()}/approve", new { reason = "Hotfix" })).Is(HttpStatusCode.OK, "approve the newest");
await File.WriteAllTextAsync(Path.Combine(site, "index.php"), "<?php echo 4;");
await Until(async () => (await Newest("index.php")).GetProperty("classification").GetString() == "unexpected", "the next change is unexpected");
await File.WriteAllTextAsync(Path.Combine(site, "index.php"), "<?php echo 3;");
await Until(async () => Row(await Newest("index.php")) == "index.php modified approved as_expected", "back to the approved state");

var open = (await Changes("&open=true")).Count;
(await Send("POST", $"integrity/directories/{siteId}/baselines", new { reason = "With the web shell" })).Is(HttpStatusCode.Conflict, "no baseline with a malicious file", "malicious_file_present");
File.Delete(Path.Combine(site, "logs", "shell.php"));
await Until(async () => (await Changes("&search=shell.php"))[0].GetProperty("changeType").GetString() == "deleted", "the malicious file is removed from the server");
var second = await Send("POST", $"integrity/directories/{siteId}/baselines", new { reason = "Release 1.1" });
Check.That(second.Body!.Value.GetProperty("version").GetInt32() == 2 && open > 1, "a second baseline");
Check.That((await Changes("&open=true")).Select(c => c.GetProperty("classification").GetString()).Distinct().SequenceEqual(["confirmed_malicious"]), "settles open changes, except malicious ones");
var history = (await Send("GET", $"integrity/directories/{siteId}/baselines")).Items;
Check.That(history.Select(b => $"{b.GetProperty("version").GetInt32()} {b.GetProperty("status").GetString()} {b.GetProperty("reason").GetString()}").SequenceEqual(["2 trusted Release 1.1", "1 superseded Release 1.0"]), "the history of baselines stays");
foreach (var sql in new[] { "update integrity_baseline_files set size = 0", "delete from integrity_baselines", "update integrity_baselines set reason = 'x'", "update file_change_events set path = 'x'", "delete from file_change_events", "delete from file_approvals" })
{
    var refused = false;
    try { await api.InTenant(org, db => db.Database.ExecuteSqlRawAsync(sql)); }
    catch (Npgsql.PostgresException e) { refused = e.SqlState == "42501"; }
    Check.That(refused, $"the application cannot run: {sql}");
}

var figures = (await Send("GET", "integrity/overview")).Body!.Value;
int Figure(string name) => figures.GetProperty(name).GetInt32();
var days = figures.GetProperty("days").EnumerateArray().ToList();
Check.That(Figure("servers") == 1 && Figure("serversReporting") == 1 && Figure("directories") == 2 && Figure("directoriesWithBaseline") == 1 && Figure("openUnexpected") == 0
    && Figure("openSuspicious") == 0 && Figure("confirmedMalicious") == 1 && figures.GetProperty("lastComparedAt").ValueKind == JsonValueKind.Null
    && Figure("files") == await api.InTenant(org, db => db.Set<MonitoredFile>().CountAsync()), $"figures of the start page: {figures}");
Check.That(days.Count == 14 && days.Sum(d => d.GetProperty("approved").GetInt32() + d.GetProperty("unexpected").GetInt32() + d.GetProperty("suspicious").GetInt32())
    == await api.InTenant(org, db => db.Set<FileChangeEvent>().CountAsync()) && days[^1].GetProperty("suspicious").GetInt32() == 1, "changes by day add up");
var nothing = (await Send("GET", "integrity/overview", by: bob, inOrg: other)).Body!.Value;
Check.That(nothing.GetProperty("servers").GetInt32() == 0 && nothing.GetProperty("files").GetInt32() == 0 && nothing.GetProperty("days").EnumerateArray().All(d => d.GetProperty("approved").GetInt32() == 0), "another organization has none of it");

// Leaving files out is recorded, and does not look like a deletion.
var count = (await Changes()).Count;
(await Send("PATCH", $"integrity/directories/{siteId}", new { exclude = new[] { "cache/**", "while-*" } })).Is(HttpStatusCode.OK, "change the patterns");
await Until(async () => !await api.InTenant(org, db => db.Set<MonitoredFile>().AnyAsync(f => f.Path.StartsWith("while-"))), "newly excluded files are forgotten");
Check.That((await Changes()).Count == count, "without a change event");

// A storm: many files at once are few alerts.
alertsBefore = Alerts(ann);
Directory.CreateDirectory(Path.Combine(site, "many"));
await Task.WhenAll(Enumerable.Range(0, 1500).Select(i => File.WriteAllTextAsync(Path.Combine(site, "many", $"{i}.txt"), $"{i}")));
await Until(async () => await api.InTenant(org, db => db.Set<FileChangeEvent>().CountAsync(c => c.Path.StartsWith("many/") && c.ChangeType == FileChangeType.Created)) == 1500, "1,500 files at once all arrive, each once", 90);
Check.That(Alerts(ann) - alertsBefore is > 0 and < 30, $"with few alerts: {Alerts(ann) - alertsBefore}");
Check.That(await api.InTenant(org, db => db.Set<Notification>().CountAsync(n => n.UserId == ann.Id && n.Emailed)) <= AlertSender.MaxEmailsPerHour, "and at most 10 emails an hour");
await stopAgent();

// --- Repeated, missing and poisonous events (AC-036, AC-056)
using var hand = NewClient(DeviceIdentity.Load(data));
var last = await api.InTenant(org, db => db.Set<Agent>().Where(a => a.Id == agentId).Select(a => a.LastSequence).SingleAsync());
FileEvent Ev(long sequence, string path, string type = "file", Guid? directory = null, Guid? scan = null) =>
    new(sequence, directory ?? siteId, type, type.StartsWith("scan", StringComparison.Ordinal) ? null : path, type == "file" ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path))) : null,
        type == "file" ? 1 : null, "0644", "0:0", scan, DateTimeOffset.UtcNow);
var answers = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => hand.SendAsync([Ev(last + 1, "hand-1"), Ev(last + 2, "hand-2")], default)));
api.Publish();
Check.That(answers.All(a => a.AcceptedThrough == last + 2) && (await Changes("&search=hand-")).Count == 2, "repeated events have no effect");
Check.That(answers[0].Instructions.ResyncId is null, "no comparison is needed");
var gap = await hand.SendAsync([Ev(last + 10, "after-gap")], default);
Check.That(gap.Instructions.ResyncId is not null && (await AuditActions()).Contains("agent.sequence_gap"), "a gap is recorded and asks for a full comparison");
Check.That((await Send("GET", $"agents/{agentId}")).Body!.Value.GetProperty("resynchronizing").GetBoolean(), "and is visible");
Check.That((await hand.HeartbeatAsync(Beat(done: Guid.NewGuid()), default)).ResyncId == gap.Instructions.ResyncId && (await hand.HeartbeatAsync(Beat(done: gap.Instructions.ResyncId), default)).ResyncId is null, "until the agent has done it");
var next = last + 11;
foreach (var (name, bad) in new (string, FileEvent)[]
{
    ("another directory", Ev(next, "x", directory: Guid.NewGuid())), ("..", Ev(next, "../x")), ("absolute", Ev(next, "/x")), ("no hash", Ev(next, "x") with { Sha256 = null }), ("bad hash", Ev(next, "x") with { Sha256 = "zz" }),
    ("NUL", Ev(next, "a\0b")), ("long path", Ev(next, new string('ä', 1100))), ("unknown type", Ev(next, "x", "explode")), ("no scan", Ev(next, "", "scan_completed")), ("negative size", Ev(next, "x") with { Size = -1 }),
}) Check.That(await Refusal(() => hand.SendAsync([bad], default)) is { } r && r.Contains("400"), $"refused event: {name}");
Check.That(await Refusal(() => hand.SendAsync([Ev(next, "a"), Ev(next + 2, "b")], default)) is not null, "numbers with a hole in one request");
Check.That(await Refusal(() => hand.SendAsync([.. Enumerable.Range(0, 501).Select(i => Ev(next + i, $"{i}"))], default)) is not null, "too many events");

// A deletion that nobody saw: the file is missing in a full comparison.
var scan = Guid.NewGuid();
await hand.SendAsync([Ev(next, "", "scan_started", scan: scan), Ev(next + 1, "index.php", scan: scan), Ev(next + 2, "", "scan_completed", scan: scan)], default);
api.Publish();
Check.That((await Changes("&search=hand-1")).Any(c => Row(c) == "hand-1 deleted approved as_expected") && (await Changes("&search=style.css")).Any(c => Row(c) == "style.css deleted unexpected expected_file_missing" && c.GetProperty("decidedAt").ValueKind == JsonValueKind.Null), "what a full comparison does not see is gone");

// The same message twice, and late: the state is right anyway.
var processor = services.GetRequiredService<IMessageProcessor>();
var subscription = services.GetRequiredService<IEnumerable<Subscription>>().Single(s => s.Consumer == ChangeProcessor.Consumer);
var total = (await Changes()).Count;
byte[] Envelope(Guid id) => JsonSerializer.SerializeToUtf8Bytes(new Envelope(id, "agent.events.received", 1, org, DateTimeOffset.UtcNow, "test-correlation", null,
    JsonSerializer.SerializeToElement(new AgentEventsReceived(agentId, 1, 1), JsonSerializerOptions.Web)), JsonSerializerOptions.Web);
await hand.SendAsync([Ev(next + 3, "redelivered.txt")], default);
var id = Guid.NewGuid();
await Task.WhenAll(Enumerable.Range(0, 4).Select(i => processor.ProcessAsync(subscription, Envelope(i < 2 ? id : Guid.NewGuid()), default)));
api.Publish();
Check.That((await Changes("&search=redelivered")).Count == 1, "simultaneous and repeated messages process events once");

// --- Silence and return (AC-038)
var monitor = services.GetRequiredService<AgentMonitor>();
Check.That(await monitor.RunOnceAsync(default) == 0, "a reporting agent is not silent");
api.Time.Offset = AgentMonitor.SilentAfter + TimeSpan.FromSeconds(30);
var found = await Task.WhenAll(monitor.RunOnceAsync(default), monitor.RunOnceAsync(default));
Check.That(found.Sum() == 1 && await monitor.RunOnceAsync(default) == 0, "a silent agent is found once");
api.Time.Offset = TimeSpan.Zero;
api.Publish();
Check.That((await Send("GET", $"agents/{agentId}")).Text("status") == "silent" && await api.InTenant(org, db => db.Set<Notification>().CountAsync(n => n.UserId == ann.Id && n.Kind == "agent.silent")) == 1, "it is shown, with one alert");
await hand.HeartbeatAsync(Beat(), default);
Check.That((await Send("GET", $"agents/{agentId}")).Text("status") == "active" && (await AuditActions()).Contains("agent.returned"), "until it reports again");
await hand.HeartbeatAsync(Beat("b"), default);
Check.That((await AuditActions()).Contains("agent.program_changed"), "another program with the same version is a signal");
api.Publish();

// --- Alerts of a member
var mine = (await Send("GET", "notifications?limit=100")).Items;
Check.That(mine.Count > 3 && mine.All(n => n.GetProperty("data").ValueKind == JsonValueKind.Object) && !mine.Any(n => n.ToString().Contains(".php")), "alerts hold IDs and numbers, no paths");
Check.That((await Send("GET", "notifications", by: vic)).Items.Count == 0, "a member sees only their own");
var unread = (await Send("GET", "notifications/unread-count")).Body!.Value.GetProperty("unread").GetInt32();
Check.That((await Send("POST", "notifications/read", new { id = mine[0].GetProperty("id").GetGuid() })).Body!.Value.GetProperty("unread").GetInt32() == unread - 1, "read one");
Check.That((await Send("POST", "notifications/read", new { id = mine[1].GetProperty("id").GetGuid() }, vic)).Body!.Value.GetProperty("unread").GetInt32() == 0
    && (await Send("GET", "notifications/unread-count")).Body!.Value.GetProperty("unread").GetInt32() == unread - 1, "nobody can read the alerts of someone else");
Check.That((await Send("POST", "notifications/read", new { })).Body!.Value.GetProperty("unread").GetInt32() == 0 && (await Send("GET", "notifications?unread=true")).Items.Count == 0, "read all");
Check.That((await Send("GET", "notifications/preferences")).Body!.Value.GetProperty("email").GetBoolean() && !(await Send("GET", "notifications/preferences", by: vic)).Body!.Value.GetProperty("inApp").GetBoolean(), "defaults depend on what a member can do");
(await Send("PUT", "notifications/preferences", new { inApp = false, email = false })).Is(HttpStatusCode.OK, "switch alerts off");
(await Send("PUT", "notifications/preferences", new { inApp = true, email = false }, vic)).Is(HttpStatusCode.OK, "switch them on");
var (annBefore, vicBefore) = (Alerts(ann), Alerts(vic));
await hand.SendAsync([Ev(next + 4, "new.php")], default);
api.Publish();
Check.That(Alerts(ann) == annBefore && Alerts(vic) == vicBefore + 1 && api.Mail.Count(vic.Email) == 0, "the choice counts");

// --- Revoking (AC-034), other tenants, and enrolling again
Check.That((await Send("GET", "agents", by: bob, inOrg: other)).Items.Count == 0 && (await Send("GET", "integrity/changes", by: bob, inOrg: other)).Items.Count == 0, "another organization sees nothing");
(await Send("GET", $"agents/{agentId}", by: bob, inOrg: other)).Is(HttpStatusCode.NotFound, "nor by ID");
(await Send("POST", $"agents/{agentId}/revoke", by: vic)).Is(HttpStatusCode.Forbidden, "a Viewer cannot revoke");
(await Send("POST", $"agents/{agentId}/revoke")).Is(HttpStatusCode.NoContent, "revoke");
Check.That(await Refusal(() => hand.HeartbeatAsync(Beat(), default)) is { } gone && gone.StartsWith("AgentRefused", StringComparison.Ordinal), "a revoked agent is refused at the next request");
(await Send("POST", "integrity/directories", new { agentId, path = root })).Is(HttpStatusCode.Conflict, "no new directory for it", "agent_revoked");
using var again = NewClient();
await Enrol(again, await NewToken(server));
Check.That(again.Identity.AgentId == agentId && (await again.HeartbeatAsync(Beat(), default)).ResyncId is not null && (await again.SettingsAsync(default)).Directories.Count == 2, "enrolling again keeps the agent's directories and asks for everything");
Check.That((await again.SendAsync([Ev(1, "first-again.txt")], default)).AcceptedThrough == 1, "and numbers start again");

var actions = (await AuditActions()).ToHashSet();
string[] wanted = ["agent.token_created", "agent.enrolled", "agent.certificate_renewed", "agent.revoked", "agent.silent", "directory.added", "directory.changed", "baseline.approved",
    "change.approved", "change.confirmed_malicious", "notifications.preferences_changed"];
Check.That(wanted.All(actions.Contains), $"in the audit log: missing {string.Join(", ", wanted.Except(actions))}");
Check.That((await Send("GET", "audit-logs/verification")).Body!.Value.GetProperty("valid").GetBoolean(), "the audit log is valid");
Check.That(!(await api.InTenant(org, db => db.Set<AuditLog>().Select(a => a.Data).ToListAsync())).Any(d => d.Contains(".php") || d.Contains("Release")), "without file names or reasons");

api.Publish();
foreach (var folder in new[] { root, data, outside }) Directory.Delete(folder, true);
return Check.Summary("FileIntegrity");
