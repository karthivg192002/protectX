using System.Net;
using System.Text;
using System.Text.Json;
using MailKit.Net.Smtp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using protectZ.application.Common.Email;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.domain.Modules.Assets;
using RabbitMQ.Client;

// Run through scripts/test-database.sh. Fault injection for P1-06: nothing is lost and nothing is applied twice.
async Task<T> Sql<T>(string sql, string role = "ops")
{
    await using var connection = new NpgsqlConnection(TestApi.Connection(role));
    await connection.OpenAsync();
    await using var command = new NpgsqlCommand(sql, connection);
    return (T)(await command.ExecuteScalarAsync())!;
}
Task<long> Waiting() => Sql<long>("select count(*) from outbox_messages where published_at is null");
async Task Eventually(Func<Task<bool>> condition, string name, int seconds = 20)
{
    for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; await Task.Delay(50))
        if (await condition()) { Check.That(true, name); return; }
    Check.That(false, name);
}
static async Task<Guid> ViewerRole(TestApi api, Person by, Guid org) =>
    (await api.Send("GET", "roles", by, org: org)).Items.Single(r => r.GetProperty("key").GetString() == "viewer").GetProperty("id").GetGuid();
static MessageProcessor Processor(TestApi api) => (MessageProcessor)api.Services.GetRequiredService<IMessageProcessor>();
static byte[] Tagged(Guid id, Guid? org, string tag) => JsonSerializer.SerializeToUtf8Bytes(new
{
    messageId = id, type = "test.tagged", version = 1, organizationId = org, occurredAt = DateTimeOffset.UtcNow, correlationId = "test", data = new { tag },
}, new JsonSerializerOptions(JsonSerializerDefaults.Web));

// =============== Without a broker: outbox, relay and inbox
{
    var stop = new StopAfterPublishing();
    await using var api = await TestApi.StartAsync(services: s =>
    {
        s.AddMessageHandler<TagHandler>(TagHandler.Consumer, TagMessage.Type);
        s.Replace(ServiceDescriptor.Singleton<IMessageTransport>(p => { stop.Inner = ActivatorUtilities.CreateInstance<DirectTransport>(p); return stop; }));
    });
    // Suites that ran before in the same database leave messages, some encrypted with keys that are gone. The checks
    // below count all messages, so they start from an empty outbox.
    await Sql<int>("delete from outbox_messages; select 1");
    var ann = await api.NewPerson("msg-ann");
    var org = await api.NewOrganization(ann);
    var other = await api.NewOrganization(ann);
    var created = JsonDocument.Parse(await Sql<string>($"select payload::text from outbox_messages where message_type = 'organization.created.v1' and organization_id = '{org}'")).RootElement;
    Check.That(created.GetProperty("type").GetString() == "organization.created" && created.GetProperty("version").GetInt32() == 1
        && created.GetProperty("organizationId").GetGuid() == org && created.GetProperty("correlationId").GetString()!.Length > 0
        && created.GetProperty("data").GetProperty("kind").GetString() == "organization", $"organization.created: {created}");

    var asset = await api.Send("POST", "assets", ann, new { type = "domain", identifier = "msg.example", name = "Secret name" }, org);
    var registered = JsonDocument.Parse(await Sql<string>("select payload::text from outbox_messages where message_type = 'asset.registered.v1'")).RootElement;
    Check.That(registered.GetProperty("data").GetRawText().Replace(" ", "") is var data && data.Contains($"\"assetId\":\"{asset.Id}\"") && data.Contains("\"type\":\"domain\"")
        && !registered.ToString().Contains("Secret"), $"asset.registered: {registered}");
    (await api.Send("POST", "assets", ann, new { type = "domain", identifier = "MSG.example", name = "x" }, org)).Is(HttpStatusCode.Conflict, "duplicate");
    Check.That(await Sql<long>("select count(*) from outbox_messages where message_type = 'asset.registered.v1'") == 1, "a refused change sends nothing");

    // Emails: encrypted, sent once, and never after their link has expired.
    var roleId = await ViewerRole(api, ann, org);
    Task<Reply> Invite(string email) => api.Send("POST", $"organizations/{org}/invitations", ann, new { email, roleId });
    api.Publish();
    (await Invite("one@test.example")).Is(HttpStatusCode.Created, "invite");
    var stored = await Sql<string>("select payload::text from outbox_messages where message_type = 'email.requested.v1'");
    Check.That(!stored.Contains("one@test") && !stored.Contains("token="), "address and link are encrypted in the outbox");

    // The process stops after publishing and before marking: everything is published again.
    stop.Active = true;
    try { await api.Services.GetRequiredService<IOutboxRelay>().PublishPendingAsync(new CancellationToken()); Check.That(false, "relay stops"); }
    catch (Exception e) when (e is AggregateException) { }
    stop.Active = false;
    Check.That(api.Mail.Count("one@test.example") == 1 && await Waiting() > 0, "published but not marked");
    api.Publish();
    Check.That(api.Mail.Count("one@test.example") == 1 && await Waiting() == 0, "second publication sends no second email");

    await Invite("late@test.example");
    api.Time.Offset = TimeSpan.FromDays(8);
    api.Publish();
    api.Time.Offset = TimeSpan.Zero;
    Check.That(api.Mail.Count("late@test.example") == 0 && await Waiting() == 0, "an email with an expired link is not sent");

    api.Mail.Failure = () => new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable, "no such user");
    var envelope = Encoding.UTF8.GetBytes(stored.Replace(JsonDocument.Parse(stored).RootElement.GetProperty("messageId").GetString()!, Guid.NewGuid().ToString()));
    var email = api.Services.GetServices<Subscription>().Single(s => s.Consumer == EmailDelivery.Consumer);
    await Processor(api).ProcessAsync(email, envelope, default);
    Check.That(true, "a refused recipient is not an error");
    api.Mail.Failure = () => new SmtpCommandException(SmtpErrorCode.MessageNotAccepted, SmtpStatusCode.ServiceNotAvailable, "busy");
    envelope = Encoding.UTF8.GetBytes(stored.Replace(JsonDocument.Parse(stored).RootElement.GetProperty("messageId").GetString()!, Guid.NewGuid().ToString()));
    try { await Processor(api).ProcessAsync(email, envelope, default); Check.That(false, "a busy mail server is an error"); }
    catch (SmtpCommandException) { Check.That(true, "a busy mail server is an error"); }
    api.Mail.Failure = () => null;
    await Processor(api).ProcessAsync(email, envelope, default);
    Check.That(api.Mail.Count("one@test.example") == 2, "a failed attempt leaves no inbox entry, so the next one works");

    // Inbox: effects in the database happen exactly once.
    var tagged = api.Services.GetServices<Subscription>().Single(s => s.Consumer == TagHandler.Consumer);
    Task<int> Tags(Guid inOrg, string tag) => api.InTenant(inOrg, db => db.Set<AssetTag>().CountAsync(t => t.Name.StartsWith(tag)));
    for (var round = 0; round < 10; round++)
    {
        var message = Tagged(Guid.NewGuid(), org, $"same{round}");
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Processor(api).ProcessAsync(tagged, message, default)));
    }
    Check.That(await Tags(org, "same") == 10, $"simultaneous deliveries are applied once: {await Tags(org, "same")}");
    Check.That(await Tags(other, "same") == 0, "a message stays in its organization");
    try { await Processor(api).ProcessAsync(tagged, Tagged(Guid.NewGuid(), org, $"for:{other}"), default); Check.That(false, "handler cannot write to another tenant"); }
    catch (DbUpdateException e) { Check.That(e.InnerException is PostgresException { SqlState: "42501" }, "handler cannot write to another tenant"); }

    TagHandler.FailAfterSaving = true;
    var half = Tagged(Guid.NewGuid(), org, "half");
    try { await Processor(api).ProcessAsync(tagged, half, default); } catch (InvalidOperationException) { }
    Check.That(await Tags(org, "half") == 0, "a failed handler changes nothing");
    TagHandler.FailAfterSaving = false;
    await Processor(api).ProcessAsync(tagged, half, default);
    Check.That(await Tags(org, "half") == 1, "and succeeds on the next attempt");
    foreach (var bad in new[] { "", "null", "{}", "not json", """{"messageId":"x"}""" })
    {
        try { await Processor(api).ProcessAsync(tagged, Encoding.UTF8.GetBytes(bad), default); Check.That(false, $"unreadable: {bad}"); }
        catch (JsonException) { Check.That(true, "unreadable"); }
    }

    // Two relays at once share the work.
    for (var i = 0; i < 30; i++) await Invite($"many{i}@test.example");
    var relay = api.Services.GetRequiredService<IOutboxRelay>();
    var (before, passed) = (api.Mail.Attempts, stop.Calls);
    await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => relay.PublishPendingAsync(default)));
    api.Publish();
    Check.That(api.Mail.Attempts - before == 30 && stop.Calls - passed == 30 && await Waiting() == 0, $"several relays publish each message once: {stop.Calls - passed}");

    // One message that cannot be published does not hold up the others.
    await Invite("stuck@test.example");
    await Invite("next@test.example");
    stop.RefuseFirst = true;
    try { await relay.PublishPendingAsync(default); } catch (AggregateException) { }
    Check.That(api.Mail.Count("next@test.example") == 1 && await Waiting() == 1, "others overtake a message that cannot be published");
    api.Publish();
    Check.That(api.Mail.Count("stuck@test.example") == 1, "which is sent later");

    await Invite("old@test.example");
    var total = await Sql<long>("select count(*) from outbox_messages");
    api.Time.Offset = TimeSpan.FromDays(6);
    await relay.PurgeAsync(default);
    Check.That(await Sql<long>("select count(*) from outbox_messages") == total, "published messages are kept for a week");
    api.Time.Offset = TimeSpan.FromDays(31);
    await relay.PurgeAsync(default);
    Check.That(await Sql<long>("select count(*) from outbox_messages") == 1 && await Waiting() == 1, "then deleted, but never an unpublished one");
    Check.That(await Sql<long>("select count(processed_at) from inbox_messages") == 0, "old inbox entries are deleted");
    api.Time.Offset = TimeSpan.Zero;
    api.Publish();
}

// =============== With a broker
if (Environment.GetEnvironmentVariable("PROTECTZ_TEST_RABBITMQ") is not { Length: > 0 } broker)
{
    Console.WriteLine("SKIPPED: the RabbitMQ tests, because PROTECTZ_TEST_RABBITMQ is not set.");
    return Check.Summary("Messaging (without broker)");
}
{
    using var proxy = new BrokerProxy(new Uri(broker));
    await using var direct = await new ConnectionFactory { Uri = new Uri(broker) }.CreateConnectionAsync();
    await using var admin = await direct.CreateChannelAsync();
    int[] delays = [200, 400, 600];
    string[] consumers = [EmailDelivery.Consumer, TagHandler.Consumer];
    string[] queues = [.. consumers.SelectMany(c => delays.Select(d => $"{c}.retry.{d}").Concat([c, $"{c}.dlq"]))];
    foreach (var queue in queues) await admin.QueueDeleteAsync(queue);
    async Task<uint> Depth(string queue) => (await admin.QueueDeclarePassiveAsync(queue)).MessageCount;
    async Task<bool> Empty() { foreach (var q in queues) if (await Depth(q) > 0) return false; return true; }

    proxy.Down();
    Task<TestApi> Start() => TestApi.StartAsync(new()
    {
        ["ConnectionStrings:RabbitMq"] = proxy.Address, ["Messaging:PollInterval"] = "00:00:00.050",
        ["Messaging:RetryDelays:0"] = "00:00:00.200", ["Messaging:RetryDelays:1"] = "00:00:00.400", ["Messaging:RetryDelays:2"] = "00:00:00.600",
    }, s => s.AddMessageHandler<TagHandler>(TagHandler.Consumer, TagMessage.Type));
    var api = await Start();
    api.Mail.Refresh = () => { };
    var bob = await api.NewPerson("msg-bob");
    var org = await api.NewOrganization(bob);
    var roleId = await ViewerRole(api, bob, org);
    async Task Invite(string email) => (await api.Send("POST", $"organizations/{org}/invitations", bob, new { email, roleId })).Is(HttpStatusCode.Created, $"invite {email}");
    async Task Send(string tag)
    {
        await api.InTenant(org, async db => { db.AddMessage(org, "test", new TagMessage(tag)); return await db.SaveChangesAsync(); });
    }
    Task<int> Tags(string prefix) => api.InTenant(org, db => db.Set<AssetTag>().CountAsync(t => t.Name.StartsWith(prefix)));

    // The broker is away: requests work and messages wait.
    await Invite("away@test.example");
    await Task.Delay(300);
    Check.That(await Waiting() >= 2 && api.Mail.Attempts == 0, "messages wait while the broker is away");
    proxy.Up();
    await Eventually(async () => api.Mail.Count("away@test.example") == 1 && await Waiting() == 0, "and are sent when it is back");

    // Retries, then success.
    var failures = 2;
    api.Mail.Failure = () => Interlocked.Decrement(ref failures) >= 0 ? new IOException("mail server away") : null;
    var start = DateTime.UtcNow;
    await Invite("retry@test.example");
    await Eventually(() => Task.FromResult(api.Mail.Count("retry@test.example") == 1), "sent after two failures");
    Check.That(DateTime.UtcNow - start > TimeSpan.FromMilliseconds(600), "after the waiting times");

    // Poison message: 4 attempts, then the dead letter queue; replay after the cause is fixed.
    api.Mail.Failure = () => new IOException("mail server away");
    var attempts = api.Mail.Attempts;
    await Invite("poison@test.example");
    await Eventually(async () => await Depth("email.send.dlq") == 1, "poison message reaches the dead letter queue");
    Check.That(api.Mail.Attempts - attempts == 4, $"after 4 attempts: {api.Mail.Attempts - attempts}");
    var dead = (await admin.BasicGetAsync("email.send.dlq", false))!;
    Check.That(Encoding.UTF8.GetString((byte[])dead.BasicProperties.Headers!["x-error"]!) == "IOException"
        && !Encoding.UTF8.GetString(dead.Body.Span).Contains("poison@"), "with the kind of error, without the address");
    await admin.BasicNackAsync(dead.DeliveryTag, false, true);
    var letters = api.Services.GetRequiredService<IDeadLetters>();
    Check.That(await letters.ReplayAsync(EmailDelivery.Consumer, default) == 1, "replay while it still fails");
    await Eventually(async () => await Depth("email.send.dlq") == 1 && api.Mail.Attempts - attempts == 8, "comes back after all attempts");
    api.Mail.Failure = () => null;
    Check.That(await letters.ReplayAsync(EmailDelivery.Consumer, default) == 1, "replay after the repair");
    await Eventually(() => Task.FromResult(api.Mail.Count("poison@test.example") == 1), "is sent");
    try { await letters.ReplayAsync("nobody", default); Check.That(false, "unknown consumer"); }
    catch (ArgumentException) { Check.That(true, "unknown consumer"); }

    // Unreadable messages skip the retries.
    await admin.BasicPublishAsync("sm.events", TagMessage.Type, Encoding.UTF8.GetBytes("not json"));
    await Eventually(async () => await Depth("test.tags.dlq") == 1, "unreadable message goes to the dead letter queue", 5);
    await admin.QueuePurgeAsync("test.tags.dlq");

    // The same message delivered again, by the broker or by an operator.
    var twice = Tagged(Guid.NewGuid(), org, "twice");
    for (var i = 0; i < 5; i++) await admin.BasicPublishAsync("sm.events", TagMessage.Type, twice);
    await Eventually(async () => await Tags("twice") == 1, "delivered five times");
    await Send("after");
    await Eventually(async () => await Tags("after") == 1 && await Empty(), "queue empty again");
    Check.That(await Tags("twice") == 1 && await Depth("test.tags.dlq") == 0, "applied once");

    // Someone deletes the queue while the API runs.
    await admin.QueueDeleteAsync("test.tags");
    await Send("deleted");
    await Eventually(async () => await Tags("deleted") == 1, "a deleted queue is created again and nothing is lost");

    // Connections break again and again while messages flow, and some handlers fail.
    TagHandler.FailEvery = 7;
    using var chaos = new CancellationTokenSource();
    var cutter = Task.Run(async () =>
    {
        while (!chaos.IsCancellationRequested) { await Task.Delay(Random.Shared.Next(150, 700)); proxy.Cut(); }
    });
    const int Many = 300;
    for (var i = 0; i < Many; i++) { await Send($"storm{i:000}"); if (i % 10 == 0) await Task.Delay(100); }
    chaos.Cancel();
    await cutter;
    TagHandler.FailEvery = 0;
    await Eventually(async () => await Waiting() == 0 && await Tags("storm") + (int)await Depth("test.tags.dlq") >= Many, "every message arrives in spite of broken connections", 60);
    await letters.ReplayAsync(TagHandler.Consumer, default);
    await Eventually(async () => await Tags("storm") == Many && await Empty(), "none is lost", 30);
    Check.That(await Tags("storm") == Many && TagHandler.Runs > Many, $"none is applied twice, although {TagHandler.Runs - Many} attempts were repeated or failed");
    Check.That(await Depth("test.tags.dlq") == 0, "no dead letters are left");

    // The process stops while it handles a message.
    TagHandler.Hang = true;
    var runs = TagHandler.Runs;
    await Send("stopped");
    await Eventually(() => Task.FromResult(TagHandler.Runs > runs), "handling has started");
    await api.DisposeAsync();
    TagHandler.Hang = false;
    await Eventually(async () => await Depth("test.tags") == 1, "the message is back in the queue");
    api = await Start();
    await Eventually(async () => await Tags("stopped") == 1, "and the next process handles it");
    await api.DisposeAsync();
    foreach (var queue in queues) await admin.QueueDeleteAsync(queue);
}
return Check.Summary("Messaging");

sealed record TagMessage(string Tag) : MessageData
{
    public const string Type = "test.tagged.v1";
    public override string MessageType => Type;
}

/// <summary>Adds a row with a unique suffix each time it runs, so that running twice shows.</summary>
sealed class TagHandler : MessageHandler
{
    public const string Consumer = "test.tags";
    public static bool FailAfterSaving, Hang;
    public static int FailEvery, Runs;

    public override async Task HandleAsync(Envelope message, ProtectZDbContext db, CancellationToken ct)
    {
        var run = Interlocked.Increment(ref Runs);
        var tag = message.Read<TagMessage>().Tag;
        var org = tag.StartsWith("for:") ? Guid.Parse(tag[4..]) : message.OrganizationId!.Value;
        db.Add(new AssetTag { OrganizationId = org, Name = $"{tag}-{Guid.NewGuid():N}" });
        await db.SaveChangesAsync(ct);
        if (Hang) await Task.Delay(Timeout.Infinite, ct);
        if (FailAfterSaving || (FailEvery > 0 && run % FailEvery == 0)) throw new InvalidOperationException("test");
    }
}

/// <summary>Publishes, then fails, as if the process had stopped before the message was marked.</summary>
sealed class StopAfterPublishing : IMessageTransport
{
    public IMessageTransport Inner = null!;
    public bool Active, RefuseFirst;
    public int Calls;

    public async Task PublishAsync(Guid messageId, string messageType, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        Interlocked.Increment(ref Calls);
        if (RefuseFirst) { RefuseFirst = false; throw new InvalidOperationException("refused"); }
        await Inner.PublishAsync(messageId, messageType, payload, ct);
        if (Active) throw new InvalidOperationException("stopped");
    }
}
