using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using OtpNet;
using protectZ.api;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.api.Modules.Identity;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.Identity;

// Run through scripts/test-database.sh. TC-IAM-001, 002, 003
string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is not set.");
string Connection(string role) => new NpgsqlConnectionStringBuilder
{
    Host = Env("PROTECTZ_TEST_PGHOST"), Port = int.Parse(Env("PROTECTZ_TEST_PGPORT")), Database = Env("PROTECTZ_TEST_PGDATABASE"),
    Username = $"sm_{role}", Password = Env($"SM_{role.ToUpperInvariant()}_PASSWORD"),
}.ConnectionString;
await using (var db = new ProtectZDbContext(DatabaseNaming.Options<ProtectZDbContext>(Connection("migrator")))) await db.Database.MigrateAsync();

var mail = Directory.CreateTempSubdirectory("protectz-mail").FullName;
var keys = Directory.CreateTempSubdirectory("protectz-keys").FullName;
var time = new MovableTime();
var logs = new AllLogs();

WebApplication Build(string environment, Dictionary<string, string?>? changes = null)
{
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
    builder.Logging.ClearProviders().AddProvider(logs).SetMinimumLevel(LogLevel.Debug);
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:Database"] = Connection("app"),
        ["ConnectionStrings:AuthDatabase"] = Connection("auth"),
        ["ConnectionStrings:Ops"] = Connection("ops"),
        ["ConnectionStrings:RabbitMq"] = "",
        ["Messaging:PollInterval"] = "1.00:00:00", // Publish is called when emails are read.
        ["Auth:PublicUrl"] = "https://app.example.test/",
        ["Auth:CheckBreachedPasswords"] = "false",
        ["Auth:CredentialRequestsPerMinute"] = "10000",
        ["DataProtection:KeyDirectory"] = keys,
        ["Email:From"] = "no-reply@example.test",
        ["Email:PickupDirectory"] = mail,
        ["ForwardedHeaders:KnownProxies:0"] = "127.0.0.1", // So that tests can sign in from several addresses.
    });
    if (changes is not null) builder.Configuration.AddInMemoryCollection(changes);
    builder.AddProtectZ();
    builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
    builder.Services.Replace(ServiceDescriptor.Singleton<TimeProvider>(time));
    var app = builder.Build();
    app.UseApi();
    return app;
}
async Task<T> Sql<T>(string role, string sql)
{
    await using var connection = new NpgsqlConnection(Connection(role));
    await connection.OpenAsync();
    await using var command = new NpgsqlCommand(sql, connection);
    return (T)(await command.ExecuteScalarAsync())!;
}
async Task Denied(string role, string sql, string name)
{
    try { await Sql<object>(role, sql); Check.That(false, name); }
    catch (PostgresException e) { Check.That(e.SqlState == "42501", name); }
}

const string Password = "correct horse battery", Other = "another long password";
var app = Build(Environments.Development);
await app.StartAsync();
void Publish()
{
    while (app.Services.GetRequiredService<IOutboxRelay>().PublishPendingAsync(default).GetAwaiter().GetResult() > 0) { }
}
var c = new Client(app.Urls.First(), mail, Publish);

// --- Registration and email verification
var first = await c.Register("ida@test.example", Password);
Check.That(first.Status == HttpStatusCode.Accepted, "register returns 202");
Check.That((await c.Login("ida@test.example", Password)).Code == "email_not_verified", "login before verification");
Check.That((await c.Login("ida@test.example", Other)).Code == "invalid_credentials", "unverified account hidden without the password");
var annToken = c.LastToken("ida@test.example");
Check.That(c.Mails("ida@test.example")[^1].TextBody!.Contains("https://app.example.test/verify-email#token="), "link has the token in the fragment");
Check.That((await c.Post("verify-email", new { token = "wrong", password = Password })).Status == HttpStatusCode.BadRequest, "unknown token");
Check.That((await c.Post("verify-email", new { token = annToken })).Status == HttpStatusCode.BadRequest, "verification needs the password");
var typo = await c.Post("verify-email", new { token = annToken, password = Other });
Check.That(typo.Status == HttpStatusCode.BadRequest && typo.Body!.Value.GetProperty("errors").TryGetProperty("password", out _), "wrong password is refused");
var both = await Task.WhenAll(c.Post("verify-email", new { token = annToken, password = Password }), c.Post("verify-email", new { token = annToken, password = Password }));
Check.That(both.Count(r => r.Status == HttpStatusCode.NoContent) == 1, "verification link works once, also in parallel, and a wrong password did not use it up");

await c.Register("late@test.example", Password);
var lateToken = c.LastToken("late@test.example");
time.Offset = TimeSpan.FromHours(25);
Check.That((await c.Post("verify-email", new { token = lateToken, password = Password })).Status == HttpStatusCode.BadRequest, "expired link");
time.Offset = TimeSpan.Zero;

var again = await c.Register("IDA@test.example", Other);
Check.That(again.Status == first.Status && again.Body is null && first.Body is null, "known address gets the same answer");
Check.That(c.Mails("IDA@test.example").Single().Subject == "You already have an account", "owner is told by email");
Check.That((await c.Login("ida@test.example", Password)).Status == HttpStatusCode.OK, "existing password unchanged");

// Someone registers another person's address first.
await c.Register("victim@test.example", "password of attacker");
var attackerLink = c.LastToken("victim@test.example");
await c.Register("victim@test.example", Password);
Check.That((await c.Post("verify-email", new { token = attackerLink, password = "password of attacker" })).Status == HttpStatusCode.BadRequest, "earlier link replaced");
await c.Post("verify-email", new { token = c.LastToken("victim@test.example"), password = Password });
Check.That((await c.Login("victim@test.example", "password of attacker")).Status == HttpStatusCode.Unauthorized, "earlier password replaced");
Check.That((await c.Login("victim@test.example", Password)).Status == HttpStatusCode.OK, "owner can log in");

// ...or right after its owner (P1-15). The newest link in the owner's inbox then belongs to the stranger's
// registration, but it activates nothing without the stranger's password, which the owner does not know.
await c.Register("owner@test.example", Password);
await c.Register("owner@test.example", "password of attacker");
var strangersLink = c.LastToken("owner@test.example");
Check.That((await c.Post("verify-email", new { token = strangersLink, password = Password })).Status == HttpStatusCode.BadRequest, "the owner's password does not activate the stranger's registration");
Check.That((await c.Login("owner@test.example", "password of attacker")).Code == "email_not_verified", "the stranger's account stays unverified");
await c.Register("owner@test.example", Password);
Check.That((await c.Post("verify-email", new { token = c.LastToken("owner@test.example"), password = Password })).Status == HttpStatusCode.NoContent, "the owner registers again and verifies");
Check.That((await c.Login("owner@test.example", "password of attacker")).Status == HttpStatusCode.Unauthorized
    && (await c.Login("owner@test.example", Password)).Status == HttpStatusCode.OK, "only the owner's password works");

var racers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.Register("race@test.example", Password)));
Check.That(racers.All(r => r.Status == HttpStatusCode.Accepted), "simultaneous registrations of one address");
for (var i = 0; i < 8; i++) await c.Register("flood@test.example", Password);
Check.That(c.Mails("flood@test.example").Count == 5, "at most 5 emails per hour and address");

// --- Validation
async Task Invalid(string field, object body)
{
    var reply = await c.Post("register", body);
    Check.That(reply.Status == HttpStatusCode.BadRequest && reply.Body!.Value.GetProperty("errors").TryGetProperty(field, out _), $"invalid {field}: {reply.Body}");
}
await Invalid("password", new { email = "x@test.example", password = "short", displayName = "x" });
await Invalid("password", new { email = "x@test.example", password = new string('a', 129), displayName = "x" });
await Invalid("email", new { email = "Ann <x@test.example>", password = Password, displayName = "x" });
await Invalid("email", new { email = "x@test.example\r\nBcc: y@test.example", password = Password, displayName = "x" });
await Invalid("displayName", new { email = "x@test.example", password = Password, displayName = "a\0b" });
Check.That((await c.Login("a\0b", Password)).Status == HttpStatusCode.BadRequest, "NUL in login is 400, not 500");

// --- Login
var wrong = await c.Login("ida@test.example", Other);
var unknown = await c.Login("nobody@test.example", Other);
string Comparable(Reply r) => string.Join(",", r.Body!.Value.EnumerateObject().Where(p => p.Name != "correlationId").Select(p => p.ToString()));
Check.That(wrong.Status == HttpStatusCode.Unauthorized && wrong.Status == unknown.Status && Comparable(wrong) == Comparable(unknown), "wrong password and unknown account look the same");
var ann = await c.Login("ida@test.example", Password);
var flags = ann.CookieHeader!.ToLowerInvariant();
Check.That(flags.Contains("httponly") && flags.Contains("; secure") && flags.Contains("samesite=strict") && flags.Contains("path=/api/v1/auth"), "refresh cookie flags");
Check.That(!ann.Body.ToString()!.Contains(ann.Cookie!), "refresh token is not in the body");
var list = (await c.Sessions(ann.AccessToken)).Body!.Value.GetProperty("items").EnumerateArray().ToList();
Check.That(list.Count(s => s.GetProperty("current").GetBoolean()) == 1 && list[0].GetProperty("ip").GetString() == "127.0.0.1", "session list marks the current one");
var page1 = (await c.Sessions(ann.AccessToken, "?limit=1")).Body!.Value;
var page2 = (await c.Sessions(ann.AccessToken, $"?limit=1&cursor={page1.GetProperty("nextCursor").GetString()}")).Body!.Value;
Check.That(page1.GetProperty("items")[0].GetProperty("id").GetGuid() != page2.GetProperty("items")[0].GetProperty("id").GetGuid(), "session list pages");
Check.That((await c.Sessions(ann.AccessToken, "?limit=0")).Status == HttpStatusCode.BadRequest && (await c.Sessions(ann.AccessToken, "?cursor=x")).Status == HttpStatusCode.BadRequest, "bad paging values");

// --- Access tokens
var none = await c.Sessions(null);
Check.That(none.Status == HttpStatusCode.Unauthorized && none.Code == "unauthenticated", "no token");
var parts = ann.AccessToken.Split('.');
var header = Base64Url.EncodeToString(Encoding.UTF8.GetBytes("{\"alg\":\"none\",\"typ\":\"JWT\"}"));
Check.That((await c.Sessions($"{header}.{parts[1]}.")).Status == HttpStatusCode.Unauthorized, "unsigned token");
var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1])).RootElement;
Guid Claim(string name) => Guid.Parse(claims.GetProperty(name).GetString()!);
var foreign = new AccessTokenIssuer(Options.Create(new AccessTokenOptions { SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }), time);
Check.That((await c.Sessions(foreign.Issue(Claim("sub"), Claim("sid")).Token)).Status == HttpStatusCode.Unauthorized, "token signed with another key");
var issuer = app.Services.GetRequiredService<IAccessTokenIssuer>();
Check.That((await c.Sessions(issuer.Issue(Claim("sub"), Claim("sid")).Token)).Status == HttpStatusCode.OK, "the same token with our key works");
time.Offset = TimeSpan.FromMinutes(-11);
var old = issuer.Issue(Claim("sub"), Claim("sid")).Token;
time.Offset = TimeSpan.Zero;
Check.That((await c.Sessions(old)).Status == HttpStatusCode.Unauthorized, "expired token");

// --- Refresh rotation
Check.That((await c.Post("refresh", cookie: ann.Cookie, csrf: false)).Code == "csrf_header_missing", "refresh needs the CSRF header");
Check.That((await c.Post("logout", cookie: ann.Cookie, csrf: false)).Status == HttpStatusCode.Forbidden, "logout needs the CSRF header");
Check.That((await c.Post("refresh")).Status == HttpStatusCode.Unauthorized, "refresh without cookie");
var next = await c.Post("refresh", cookie: ann.Cookie);
Check.That(next.Status == HttpStatusCode.OK && next.Cookie != ann.Cookie && (await c.Sessions(next.AccessToken)).Status == HttpStatusCode.OK, "refresh rotates");
var reuse = await c.Post("refresh", cookie: ann.Cookie);
Check.That(reuse.Status == HttpStatusCode.Unauthorized && reuse.Code == "invalid_refresh_token", "reuse rejected");
Check.That((await c.Post("refresh", cookie: next.Cookie)).Status == HttpStatusCode.Unauthorized, "reuse ends the whole family");
Check.That((await c.Sessions(next.AccessToken)).Status == HttpStatusCode.Unauthorized, "and its access token");
Check.That(await Sql<long>("auth", "select count(*) from auth_events where event = 'refresh_token_reused'") >= 1, "reuse is recorded");

var parallel = await c.Login("ida@test.example", Password);
var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => c.Post("refresh", cookie: parallel.Cookie)));
Check.That(results.Count(r => r.Status == HttpStatusCode.OK) == 1, "parallel use of one token succeeds once");

var sliding = await c.Login("ida@test.example", Password);
time.Offset = TimeSpan.FromDays(15);
Check.That((await c.Post("refresh", cookie: sliding.Cookie)).Status == HttpStatusCode.Unauthorized, "unused for 14 days");
time.Offset = TimeSpan.Zero;
var absolute = await c.Login("ida@test.example", Password);
foreach (var day in new[] { 13, 26 })
{
    time.Offset = TimeSpan.FromDays(day);
    absolute = await c.Post("refresh", cookie: absolute.Cookie);
    Check.That(absolute.Status == HttpStatusCode.OK, $"refresh on day {day}");
}
time.Offset = TimeSpan.FromDays(31);
Check.That((await c.Post("refresh", cookie: absolute.Cookie)).Status == HttpStatusCode.Unauthorized, "session ends after 30 days");
time.Offset = TimeSpan.Zero;

// --- Logout and revocation
var leaving = await c.Login("ida@test.example", Password);
var logout = await c.Post("logout", cookie: leaving.Cookie);
Check.That(logout.Status == HttpStatusCode.NoContent && logout.Cookie == "", "logout clears the cookie");
Check.That((await c.Sessions(leaving.AccessToken)).Status == HttpStatusCode.Unauthorized, "logged-out session rejected on the next request");
Check.That((await c.Post("logout", cookie: leaving.Cookie)).Status == HttpStatusCode.NoContent, "logout twice");

var laptop = await c.Login("ida@test.example", Password);
var phone = await c.Login("ida@test.example", Password);
var phoneId = (await c.Sessions(phone.AccessToken)).Body!.Value.GetProperty("items").EnumerateArray().Single(s => s.GetProperty("current").GetBoolean()).GetProperty("id").GetGuid();
var victim = await c.Login("victim@test.example", Password);
Check.That((await c.Send(HttpMethod.Delete, $"sessions/{phoneId}", token: victim.AccessToken)).Status == HttpStatusCode.NotFound, "another user's session is 404");
Check.That((await c.Sessions(phone.AccessToken)).Status == HttpStatusCode.OK, "and stays active");
Check.That((await c.Send(HttpMethod.Delete, $"sessions/{phoneId}", token: laptop.AccessToken)).Status == HttpStatusCode.NoContent, "revoke own session");
Check.That((await c.Sessions(phone.AccessToken)).Status == HttpStatusCode.Unauthorized && (await c.Post("refresh", cookie: phone.Cookie)).Status == HttpStatusCode.Unauthorized, "revoked session cannot continue");
await Sql<object>("auth", "update users set status = 'disabled' where email = 'victim@test.example' returning 1");
Check.That((await c.Sessions(victim.AccessToken)).Status == HttpStatusCode.Unauthorized && (await c.Login("victim@test.example", Password)).Code == "invalid_credentials", "disabled user is out at once");

// --- Lockout (CL-20): per account and address, and per account from all addresses
const string Paused = "Sign-in to your account was paused";
await c.CreateUser("lock@test.example", Password);
c.From = "203.0.113.1";
for (var i = 0; i < 4; i++) await c.Login("lock@test.example", Other);
Check.That((await c.Login("lock@test.example", Password)).Status == HttpStatusCode.OK, "4 failures do not lock");
await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => c.Login("lock@test.example", Other)));
Check.That(Comparable(await c.Login("lock@test.example", Password)) == Comparable(wrong), "5 failures lock the address, also in parallel, with the same answer");
Check.That(await Sql<object>("auth", "select locked_until from users where email = 'lock@test.example'") is DBNull, "the account itself is not locked");
c.From = "203.0.113.2";
Check.That((await c.Login("lock@test.example", Password)).Status == HttpStatusCode.OK, "the owner at another address still signs in (R5)");
var pausedMail = await c.WaitForMail("lock@test.example", Paused);
Check.That(pausedMail?.TextBody?.Contains("203.0.113.1") == true && pausedMail.TextBody.Contains("/unlock#token="), "the owner gets an email with the address and an unlock link");
c.From = "203.0.113.1";
time.Offset = TimeSpan.FromMinutes(14);
Check.That((await c.Login("lock@test.example", Password)).Status == HttpStatusCode.Unauthorized, "the address stays locked for 15 minutes");
Check.That(await Sql<int>("auth", "select failures from sign_in_failures f join users u on u.id = f.user_id where u.email = 'lock@test.example' and f.client = '203.0.113.1'") == 5, "attempts during a lock are not counted");
time.Offset = TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(5);
Check.That((await c.Login("lock@test.example", Password)).Status == HttpStatusCode.OK, "and then the lock ends");
time.Offset = TimeSpan.FromMinutes(40);
for (var i = 0; i < 4; i++) await c.Login("lock@test.example", Other);
time.Offset = TimeSpan.FromMinutes(56);
for (var i = 0; i < 4; i++) await c.Login("lock@test.example", Other);
Check.That((await c.Login("lock@test.example", Password)).Status == HttpStatusCode.OK, "failures expire after 15 minutes");
time.Offset = TimeSpan.Zero;

await c.CreateUser("spread@test.example", Password);
async Task Spread(string prefix) { for (var a = 1; a <= 5; a++) { c.From = $"{prefix}.{a}"; for (var i = 0; i < 4; i++) await c.Login("spread@test.example", Other); } }
await Spread("198.51.100");
c.From = "192.0.2.99";
Check.That((await c.Login("spread@test.example", Password)).Status == HttpStatusCode.Unauthorized, "20 failures from many addresses lock the whole account");
var unlock = TokenOf(await c.WaitForMail("spread@test.example", Paused));
Check.That((await c.Post("unlock", new { token = "not-a-token" })).Status == HttpStatusCode.BadRequest, "an unknown unlock link is refused");
Check.That((await c.Post("unlock", new { token = unlock })).Status == HttpStatusCode.NoContent, "the unlock link works");
Check.That((await c.Login("spread@test.example", Password)).Status == HttpStatusCode.OK, "and ends the lock at once");
Check.That((await c.Post("unlock", new { token = unlock })).Status == HttpStatusCode.BadRequest, "the unlock link works once");
await Spread("198.51.101");
Check.That((await c.Login("spread@test.example", Password)).Status == HttpStatusCode.Unauthorized, "a new lock after unlocking");
c.Mails("spread@test.example");
await Task.Delay(300);
Check.That(c.Mails("spread@test.example").Count(m => m.Subject == Paused) == 1, "at most one unlock link an hour");
Check.That(await Sql<long>("auth", "select count(*) from auth_events e join users u on u.id = e.user_id where u.email = 'spread@test.example' and e.event in ('account_locked', 'account_unlocked')") == 3, "locks and unlocking are recorded");
c.From = null;

// --- MFA. Starts 9 minutes in the past, so that time can move on while access tokens stay valid for the real clock.
time.Offset = TimeSpan.FromMinutes(-9);
void Wait(int seconds) => time.Offset += TimeSpan.FromSeconds(seconds);
string Code(string key) => new Totp(Base32Encoding.ToBytes(key)).ComputeTotp(time.GetUtcNow().UtcDateTime);
string Text(Reply r, string name) => r.Body!.Value.GetProperty(name).GetString()!;
List<string> Codes(Reply r) => [.. r.Body!.Value.GetProperty("recoveryCodes").EnumerateArray().Select(x => x.GetString()!)];
string WrongCode(string key) { var right = Code(key); return new string([.. right.Select(d => (char)('0' + (d - '0' + 5) % 10))]); }
const string Mia = "mia@test.example";
await c.CreateUser(Mia, Password);
var passwordOnly = (await c.Login(Mia, Password)).AccessToken;
async Task<string> Me(string token)
{
    var me = await c.Send(HttpMethod.Get, "me", token: token);
    return me.Status == HttpStatusCode.OK
        ? $"{Text(me, "email")} {Text(me, "displayName")} {me.Body!.Value.GetProperty("mfaEnabled").GetBoolean()} {me.Body!.Value.GetProperty("mfaVerified").GetBoolean()}"
        : $"{(int)me.Status}";
}
Check.That(await Me(passwordOnly) == $"{Mia} Test False False", $"current user before MFA: {await Me(passwordOnly)}");
Check.That((await c.Send(HttpMethod.Get, "me")).Status == HttpStatusCode.Unauthorized, "current user needs sign-in");
Check.That((await c.Post("mfa/enrol", new { password = Password })).Status == HttpStatusCode.Unauthorized, "enrol needs sign-in");
Check.That((await c.Enrol(passwordOnly, Other)).Status == HttpStatusCode.BadRequest, "enrol needs the password");
Check.That((await c.Confirm(passwordOnly, "123456")).Code == "mfa_not_started", "confirm before enrol");
var enrolment = await c.Enrol(passwordOnly, Password);
var secret = Text(enrolment, "secret");
Check.That(Base32Encoding.ToBytes(secret).Length == 20 && Text(enrolment, "uri").StartsWith("otpauth://totp/") && Text(enrolment, "uri").Contains("issuer=protectZ") && Text(enrolment, "uri").Contains(secret), "enrol returns a 160-bit secret and URI");
var beforeMfa = await c.Login(Mia, Password);
Check.That(beforeMfa.Cookie is not null, "MFA is off until confirmed");
Check.That((await c.Confirm(passwordOnly, WrongCode(secret))).Status == HttpStatusCode.BadRequest, "wrong code does not confirm");
var confirmCode = Code(secret);
var recovery = Codes(await c.Confirm(passwordOnly, confirmCode));
Check.That(recovery.Distinct().Count() == 10, "10 recovery codes");
Check.That((await c.Sessions(beforeMfa.AccessToken)).Status == HttpStatusCode.Unauthorized && (await c.Post("refresh", cookie: beforeMfa.Cookie)).Status == HttpStatusCode.Unauthorized, "setting up MFA ends sessions that began without it");
Check.That(await Me(passwordOnly) == $"{Mia} Test True True", $"confirming MFA counts for the session that did it: {await Me(passwordOnly)}");
Check.That(await c.WaitForMail(Mia, "Two-step sign-in was set up") is not null, "user is told about MFA");

var challenge = await c.Login(Mia, Password);
Check.That(challenge.Status == HttpStatusCode.OK && challenge.Body!.Value.GetProperty("mfaRequired").GetBoolean() && challenge.Cookie is null && !challenge.Body.Value.TryGetProperty("accessToken", out _), "password alone gives a challenge and no tokens");
Check.That((await c.Verify(challenge, confirmCode)).Code == "invalid_code", "an accepted code does not work again");
Wait(30);
var mfa = await c.Verify(challenge, Code(secret));
Check.That(mfa.Status == HttpStatusCode.OK && mfa.Cookie is not null && (await c.Sessions(mfa.AccessToken)).Status == HttpStatusCode.OK, "code completes the login");
Wait(30);
Check.That((await c.Verify(challenge, Code(secret))).Code == "invalid_challenge", "challenge works once");
Check.That((await c.Post("mfa/verify", new { challengeId = "x", code = "123456" })).Code == "invalid_challenge", "unknown challenge");
var twins = new[] { await c.Login(Mia, Password), await c.Login(Mia, Password) };
var sameCode = Code(secret);
var twinResults = await Task.WhenAll(twins.Select(t => c.Verify(t, sameCode)));
Check.That(twinResults.Count(r => r.Status == HttpStatusCode.OK) == 1, "one code cannot open two sessions in parallel");
Check.That(await Sql<long>("auth", "select count(*) from user_sessions s join users u on u.id = s.user_id where u.email = 'mia@test.example' and s.mfa_verified_at is not null") == 3, "only sessions that passed MFA are marked");
var stored = await Sql<byte[]>("auth", "select secret_enc from user_mfa_methods m join users u on u.id = m.user_id where u.email = 'mia@test.example'");
Check.That(stored.AsSpan().IndexOf(Base32Encoding.ToBytes(secret)) < 0, "secret is encrypted in the database");

// Recovery codes
var typed = recovery[0].ToLowerInvariant().Replace("-", " ");
var withRecovery = await c.Verify(await c.Login(Mia, Password), typed);
Check.That(withRecovery.Status == HttpStatusCode.OK, "recovery code works, however it is typed");
Check.That((await c.Verify(await c.Login(Mia, Password), recovery[0])).Code == "invalid_code", "and only once");
Check.That(await c.WaitForMail(Mia, "A recovery code was used") is not null, "user is told about the recovery code");
var pair = new[] { await c.Login(Mia, Password), await c.Login(Mia, Password) };
Check.That((await Task.WhenAll(pair.Select(p => c.Verify(p, recovery[1])))).Count(r => r.Status == HttpStatusCode.OK) == 1, "a recovery code works once in parallel");

// Replacing the authenticator
Check.That((await c.Login("ida@test.example", Password)).Cookie is not null, "other users are not affected");
var miaId = await Sql<Guid>("auth", "select id from users where email = 'mia@test.example'");
var oldSession = await Sql<Guid>("auth", $"insert into user_sessions (id, user_id, device, ip, expires_at) values (gen_random_uuid(), '{miaId}', 'old', '127.0.0.1', now() + interval '1 day') returning id");
var weakToken = app.Services.GetRequiredService<IAccessTokenIssuer>().Issue(miaId, oldSession).Token;
Check.That(await Me(weakToken) == $"{Mia} Test True False", $"an older session has not passed MFA: {await Me(weakToken)}");
Check.That((await c.Enrol(weakToken, Password)).Code == "mfa_required", "a session without MFA cannot replace MFA");
var secret2 = Text(await c.Enrol(withRecovery.AccessToken, Password), "secret");
Check.That((await c.Confirm(weakToken, Code(secret2))).Code == "mfa_required", "or confirm the replacement");
Wait(30);
Check.That((await c.Verify(await c.Login(Mia, Password), Code(secret))).Status == HttpStatusCode.OK, "old authenticator works until the new one is confirmed");
var recovery2 = Codes(await c.Confirm(withRecovery.AccessToken, Code(secret2)));
Wait(30);
Check.That((await c.Verify(await c.Login(Mia, Password), Code(secret))).Code == "invalid_code", "old authenticator is off");
Check.That((await c.Verify(await c.Login(Mia, Password), recovery[2])).Code == "invalid_code", "old recovery codes are off");
Check.That((await c.Verify(await c.Login(Mia, Password), Code(secret2))).Status == HttpStatusCode.OK, "new authenticator works");

// Turning MFA off
{
    const string Off = "off@test.example";
    await c.CreateUser(Off, Password);
    var plain = (await c.Login(Off, Password)).AccessToken;
    Task<Reply> Disable(string token, string password, string code) => c.Send(HttpMethod.Post, "mfa/disable", new { password, code }, token);
    Check.That((await Disable(plain, Password, "123456")).Code == "mfa_not_enabled", "nothing to turn off");
    var key = Text(await c.Enrol(plain, Password), "secret");
    var spare = Codes(await c.Confirm(plain, Code(key)));
    var offId = await Sql<Guid>("auth", $"select id from users where email = '{Off}'");
    var weak = await Sql<Guid>("auth", $"insert into user_sessions (id, user_id, device, ip, expires_at) values (gen_random_uuid(), '{offId}', 'old', '127.0.0.1', now() + interval '1 day') returning id");
    Check.That((await Disable(app.Services.GetRequiredService<IAccessTokenIssuer>().Issue(offId, weak).Token, Password, spare[0])).Code == "mfa_required", "a session without MFA cannot turn it off");
    var wrongPassword = await Disable(plain, Other, spare[0]);
    var wrongCode = await Disable(plain, Password, WrongCode(key));
    Check.That(wrongPassword.Status == HttpStatusCode.BadRequest && wrongCode.Status == HttpStatusCode.BadRequest
        && wrongPassword.Body!.Value.GetProperty("errors").ToString() == wrongCode.Body!.Value.GetProperty("errors").ToString(), "password and code are needed, and the answer does not say which was wrong");
    Check.That(await Sql<int>("auth", $"select failures from sign_in_failures where user_id = '{offId}'") == 2, "wrong attempts count for the lock");
    var pending = await c.Login(Off, Password);
    Check.That((await Disable(plain, Password, spare[0])).Status == HttpStatusCode.NoContent, "MFA is turned off with a recovery code that the wrong attempt did not use up");
    Check.That(await Me(plain) == $"{Off} Test False False", $"the session stays, without MFA rights: {await Me(plain)}");
    Check.That((await c.Verify(pending, spare[1])).Code == "invalid_challenge", "a sign-in that waits for a code ends");
    Check.That((await c.Login(Off, Password)).Cookie is not null, "the password is enough now");
    Check.That(await Sql<long>("auth", $"select count(*) from user_recovery_codes where user_id = '{offId}'") == 0, "recovery codes are deleted");
    Check.That(await c.WaitForMail(Off, "Two-step sign-in was turned off") is not null, "the user is told");
}

// Guessing
Wait(30);
var open = await c.Login(Mia, Password);
for (var i = 0; i < 3; i++) await c.Verify(open, WrongCode(secret2));
open = await c.Login(Mia, Password);
for (var i = 0; i < 2; i++) await c.Verify(open, WrongCode(secret2));
Check.That((await c.Verify(open, Code(secret2))).Code == "invalid_code", "5 wrong codes lock, and a new password login does not reset the count");
Check.That((await c.Login(Mia, Password)).Code == "invalid_credentials", "the lock covers the password too");
const string ClearMia = "delete from sign_in_failures where user_id = (select id from users where email = 'mia@test.example') returning 1";
await Sql<object>("auth", ClearMia);
open = await c.Login(Mia, Password);
await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => c.Verify(open, WrongCode(secret2))));
Check.That(await Sql<int>("auth", "select failures from sign_in_failures where user_id = (select id from users where email = 'mia@test.example')") == 5, "parallel guesses stop at the lock");
await Sql<object>("auth", ClearMia);
open = await c.Login(Mia, Password);
Wait(5 * 60 + 5);
Check.That((await c.Verify(open, Code(secret2))).Code == "invalid_challenge", "challenge expires after 5 minutes");
time.Offset = TimeSpan.Zero;

// --- Cleaning up
{
    var cleaner = app.Services.GetRequiredService<IdentityCleanup>();
    var janId = Guid.NewGuid();
    await Sql<object>("auth", $"insert into users (id, email, display_name, status, security_stamp, failed_login_count) values ('{janId}', 'jan@test.example', 'Jan', 'active', 's', 0) returning id");
    foreach (var (device, expires, revoked) in new[] { ("ended", "-91 days", "null"), ("revoked", "1 day", "now() - interval '91 days'"), ("recent", "-89 days", "null"), ("running", "1 day", "null") })
        await Sql<object>("auth", $"with s as (insert into user_sessions (id, user_id, device, ip, expires_at, revoked_at) values (gen_random_uuid(), '{janId}', '{device}', '127.0.0.1', now() + interval '{expires}', {revoked}) returning id, device, expires_at) insert into refresh_tokens (id, session_id, token_hash, expires_at) select gen_random_uuid(), id, sha256(('jan' || device)::bytea), expires_at from s returning id");
    foreach (var (hash, expires) in new[] { ("a", "-8 days"), ("b", "-6 days"), ("c", "1 hour") })
        await Sql<object>("auth", $"insert into user_tokens (id, user_id, purpose, token_hash, expires_at) values (gen_random_uuid(), '{janId}', 'password_reset', sha256('jan-{hash}'::bytea), now() + interval '{expires}') returning id");
    foreach (var (address, started, until) in new[] { ("192.0.2.1", "-2 days", "null"), ("192.0.2.2", "-1 hour", "null"), ("192.0.2.3", "-2 days", "now() + interval '1 minute'") })
        await Sql<object>("auth", $"insert into sign_in_failures (id, user_id, client, failures, window_started_at, locked_until) values (gen_random_uuid(), '{janId}', '{address}', 1, now() + interval '{started}', {until}) returning id");
    Check.That(await cleaner.RunOnceAsync(default) >= 4, "old rows are deleted");
    Check.That(await Sql<string>("auth", $"select string_agg(device, ',' order by device) from user_sessions where user_id = '{janId}'") == "recent,running"
        && await Sql<long>("auth", $"select count(*) from refresh_tokens t join user_sessions s on s.id = t.session_id where s.user_id = '{janId}'") == 2
        && await Sql<long>("auth", "select count(*) from refresh_tokens where token_hash in (sha256('janended'::bytea), sha256('janrevoked'::bytea))") == 0, "sessions 90 days after their end, with their refresh tokens");
    Check.That(await Sql<long>("auth", $"select count(*) from user_tokens where user_id = '{janId}'") == 2, "links 7 days after they expired");
    Check.That(await Sql<string>("auth", $"select string_agg(client, ',' order by client) from sign_in_failures where user_id = '{janId}'") == "192.0.2.2,192.0.2.3", "failure counters after a day, unless a lock runs");
}

// --- A refused sign-in takes the same time for known and unknown addresses (review finding R8)
{
    var options = app.Services.GetRequiredService<IOptions<IdentityOptions>>().Value;
    options.RefusedSignInTime = TimeSpan.FromMilliseconds(900);
    async Task<double> Refused(string email)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await c.Login(email, "not the right password");
        return watch.Elapsed.TotalMilliseconds;
    }
    var (known, missing) = (await Refused("jan@test.example"), await Refused("no-such-account@test.example"));
    Check.That(known >= 880 && missing >= 880, $"known {known:F0} ms, unknown {missing:F0} ms");
    options.RefusedSignInTime = TimeSpan.Zero;
}

// --- Password reset
const string New = "completely new password";
const string ResetSubject = "Reset your password";
Task<Reply> Forgot(string email) => c.Post("password/forgot", new { email });
Task<Reply> Reset(string token, string password) => c.Post("password/reset", new { token, password });
string TokenOf(MimeKit.MimeMessage? m) => m!.TextBody!.Split("#token=")[1].Split('\n')[0].Trim();
await c.Register("pending@test.example", Password);
var knownReply = await Forgot(Mia.ToUpperInvariant());
var unknownReply = await Forgot("nobody@test.example");
await Forgot("pending@test.example");
Check.That(knownReply.Status == HttpStatusCode.Accepted && unknownReply.Status == knownReply.Status && knownReply.Body is null && unknownReply.Body is null, "forgot answers the same for known and unknown addresses");
var firstReset = TokenOf(await c.WaitForMail(Mia, ResetSubject));
await Forgot(Mia);
var resetToken = TokenOf(await c.WaitForMail(Mia, ResetSubject, 2));
Check.That(c.Mails("nobody@test.example").Count == 0 && c.Mails("pending@test.example").All(m => m.Subject != ResetSubject), "no email without a verified account");
Check.That((await Reset(firstReset, New)).Status == HttpStatusCode.BadRequest, "a newer link replaces the older one");
Check.That((await Reset(resetToken, "short")).Status == HttpStatusCode.BadRequest, "new password is validated, and the link stays usable");
await Sql<object>("auth", ClearMia);
var waiting = await c.Login(Mia, Password);
var before = await c.Verify(await c.Login(Mia, Password), recovery2[0]);
var resets = await Task.WhenAll(Reset(resetToken, New), Reset(resetToken, New));
Check.That(resets.Count(r => r.Status == HttpStatusCode.NoContent) == 1, "reset link works once, also in parallel");
Check.That((await c.Sessions(before.AccessToken)).Status == HttpStatusCode.Unauthorized && (await c.Post("refresh", cookie: before.Cookie)).Status == HttpStatusCode.Unauthorized, "reset ends every session");
Check.That((await c.Verify(waiting, recovery2[1])).Code == "invalid_challenge", "and logins that wait for a code");
Check.That((await c.Login(Mia, Password)).Code == "invalid_credentials", "old password is off");
var afterReset = await c.Login(Mia, New);
Check.That(afterReset.Cookie is null && afterReset.Body!.Value.GetProperty("mfaRequired").GetBoolean(), "reset does not bypass MFA");
Check.That(await c.WaitForMail(Mia, "Your password was changed") is not null, "user is told about the new password");
await Forgot("lock@test.example");
var lateReset = TokenOf(await c.WaitForMail("lock@test.example", ResetSubject));
time.Offset = TimeSpan.FromMinutes(31);
Check.That((await Reset(lateReset, New)).Status == HttpStatusCode.BadRequest, "reset link expires");
time.Offset = TimeSpan.Zero;
for (var i = 0; i < 5; i++) await c.Login("lock@test.example", Other);
await Forgot("lock@test.example");
await Reset(TokenOf(await c.WaitForMail("lock@test.example", ResetSubject, 2)), New);
Check.That((await c.Login("lock@test.example", New)).Status == HttpStatusCode.OK, "reset ends a lock");
for (var i = 0; i < 6; i++) await Forgot("lock@test.example");
Check.That(await c.WaitForMail("lock@test.example", ResetSubject, 5) is not null, "5 reset emails per hour");
for (var i = 0; i < 100 && await Sql<long>("auth", "select count(*) from auth_events where event = 'password_reset_throttled'") < 3; i++) await Task.Delay(50);
Check.That(c.Mails("lock@test.example").Count(m => m.Subject == ResetSubject) == 5, "and no more");

// --- Database privileges and stored values
await Denied("auth", "delete from auth_events", "security history cannot be deleted");
await Denied("auth", "update auth_events set event = 'login_failed'", "security history cannot be changed");
foreach (var table in new[] { "user_sessions", "refresh_tokens", "user_tokens", "auth_events", "user_mfa_methods", "user_recovery_codes" })
    await Denied("app", $"select count(*) from {table}", $"sm_app cannot read {table}");
Check.That((await Sql<string>("auth", "select password_hash from users where email = 'ida@test.example'")).StartsWith("AQAAAA"), "password is hashed");
using (var scope = app.Services.CreateScope())
{
    string User(DbContext db) => new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()).Username!;
    Check.That(User(scope.ServiceProvider.GetRequiredService<ProtectZDbContext>()) == "sm_app"
        && User(scope.ServiceProvider.GetRequiredService<AuthDbContext>()) == "sm_auth", "each context uses its own role");
}

// --- Logs, checked at Debug level
string[] secrets = [Password, Other, annToken, ann.Cookie!, next.Cookie!, ann.AccessToken, secret, recovery[0], resetToken];
Check.That(logs.Lines.Count > 100 && !logs.Lines.Any(l => secrets.Any(l.Contains)), "no password or token in the logs");
await app.StopAsync();

// --- Rate limit and start-up checks
var limited = Build(Environments.Development, new() { ["Auth:CredentialRequestsPerMinute"] = "2" });
await limited.StartAsync();
var l = new Client(limited.Urls.First(), mail, () => { });
await l.Login("a@test.example", Other); await l.Login("a@test.example", Other);
Check.That((await l.Login("a@test.example", Other)).Status == HttpStatusCode.TooManyRequests && (await l.Sessions(null)).Status == HttpStatusCode.Unauthorized, "credential endpoints have their own limit");
await limited.StopAsync();

// --- Clock tolerance for authenticator codes: a phone 80 seconds behind the server, as on a computer synced to a drifting time server
await using var strict = Build(Environments.Development);
await strict.StartAsync();
var d = new Client(strict.Urls.First(), mail, Publish);
await d.CreateUser("drift@test.example", Password);
var driftToken = (await d.Login("drift@test.example", Password)).AccessToken;
var driftSecret = Text(await d.Enrol(driftToken, Password), "secret");
string Behind() => new Totp(Base32Encoding.ToBytes(driftSecret)).ComputeTotp(time.GetUtcNow().UtcDateTime.AddSeconds(-80));
Check.That((await d.Confirm(driftToken, Behind())).Status == HttpStatusCode.BadRequest, "by default a code 80 seconds old is refused");
await strict.StopAsync();
await using var tolerant = Build(Environments.Development, new() { ["Auth:TotpClockSteps"] = "3" });
await tolerant.StartAsync();
var t = new Client(tolerant.Urls.First(), mail, () => { });
var tolerantReply = await t.Confirm((await t.Login("drift@test.example", Password)).AccessToken, Behind());
Check.That(tolerantReply.Status == HttpStatusCode.OK, $"with Auth:TotpClockSteps=3 in development it is accepted: {tolerantReply.Status} {tolerantReply.Body}");
await tolerant.StopAsync();
foreach (var (key, value) in new[] { ("", ""), ("Auth:SigningKey", ""), ("Auth:SigningKey", "c2hvcnQ="), ("Email:SmtpHost", ""), ("DataProtection:KeyDirectory", ""), ("Auth:PublicUrl", ""),
    ("ConnectionStrings:RabbitMq", ""), ("ConnectionStrings:RabbitMq", "amqp://guest:guest@127.0.0.1:1"),
    // From the P1-15 review: settings that are only for development.
    ("Auth:PublicUrl", "http://app.example.test/"), ("Email:RequireTls", "false"), ("Auth:CheckBreachedPasswords", "false"), ("Email:PickupDirectory", mail),
    ("ForwardedHeaders:KnownProxies:0", "not an address"), ("Auth:TotpClockSteps", "2") })
{
    var changes = new Dictionary<string, string?>
    {
        ["Auth:SigningKey"] = Convert.ToBase64String(new byte[32]), ["ConnectionStrings:RabbitMq"] = "amqps://x:x@127.0.0.1:1", // Starts although the broker is away.
        ["Email:PickupDirectory"] = null, ["Email:SmtpHost"] = "smtp.example.test", ["Auth:CheckBreachedPasswords"] = "true",
        ["ForwardedHeaders:KnownNetworks:0"] = "10.0.0.0/8",
    };
    if (key.Length > 0) changes[key] = value;
    var started = false;
    try { var production = Build(Environments.Production, changes); await production.StartAsync(); started = true; await production.StopAsync(); }
    catch (OptionsValidationException) { }
    catch (FormatException) when (key.StartsWith("ForwardedHeaders", StringComparison.Ordinal)) { }
    Check.That(started == (key.Length == 0), $"production start with {key}='{value}'");
}

// --- Breached passwords, without calling the real service
var sha1 = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Password)));
string? asked = null;
BreachedPasswordChecker Checker(Func<HttpResponseMessage> answer) => new(
    new HttpClient(new StubHttp(r => { asked = r.RequestUri!.AbsolutePath; return answer(); })) { BaseAddress = new Uri("https://stub.test/") },
    Options.Create(new IdentityOptions()), NullLogger<BreachedPasswordChecker>.Instance);
HttpResponseMessage Range(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };
Check.That(await Checker(() => Range($"{new string('0', 35)}:4\r\n{sha1[5..]}:12")).IsBreachedAsync(Password, default), "breached password found");
Check.That(asked == $"/range/{sha1[..5]}", "only 5 characters of the hash are sent");
Check.That(!await Checker(() => Range($"{sha1[5..]}:0")).IsBreachedAsync(Password, default), "padding row ignored");
Check.That(!await Checker(() => new(HttpStatusCode.ServiceUnavailable)).IsBreachedAsync(Password, default), "outage does not block registration");

Directory.Delete(mail, true);
Directory.Delete(keys, true);
return Check.Summary("Identity");
