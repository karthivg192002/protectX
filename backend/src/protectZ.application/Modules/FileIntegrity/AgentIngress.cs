using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.FileIntegrity.Contracts;
using protectZ.domain.Common.Audit;
using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.FileIntegrity;

namespace protectZ.application.Modules.FileIntegrity;

/// <summary>What the API read from a signed request of an agent. Nothing in it is trusted until the signature was checked.</summary>
/// <param name="OrganizationId">Selector only: the agent must exist in this organization.</param>
/// <param name="Time">Milliseconds since 1970, by the agent.</param>
public sealed record AgentRequest(
    Guid OrganizationId, Guid AgentId, long Time, byte[] Signature, string Method, string Path, byte[] BodySha256, string CorrelationId);

public sealed record AgentHost(string HostName, AgentPlatform Platform, string Version, byte[]? BinarySha256);

public sealed record EnrolledAgent(Guid OrganizationId, Guid AgentId);

/// <param name="CheckedAt">End of the last comparison on the server, by its clock.</param>
public sealed record DirectoryReport(Guid Id, DirectoryStatus Status, string? Detail, DateTimeOffset? CheckedAt);

public sealed record Heartbeat(
    string Version, byte[]? BinarySha256, int QueuedEvents, int SkippedFiles, Guid? ResyncDone, IReadOnlyList<DirectoryReport> Directories);

/// <summary>What the agent should do next.</summary>
public sealed record AgentInstructions(int ConfigVersion, Guid? ResyncId);

public sealed record AgentDirectory(Guid Id, string Path, IReadOnlyList<string> Exclude);

public sealed record AgentSettings(int Version, IReadOnlyList<AgentDirectory> Directories);

public enum AgentEventType { File, Deleted, ScanStarted, ScanCompleted }

/// <param name="ScanId">Set for files that were seen while a full comparison ran.</param>
public sealed record AgentEvent(
    long Sequence, Guid DirectoryId, AgentEventType Type, string? Path, string? Sha256, long? Size, string? Mode, string? Owner, Guid? ScanId,
    DateTimeOffset OccurredAt);

/// <param name="AcceptedThrough">The agent can delete events up to this number.</param>
public sealed record EventsAccepted(long AcceptedThrough, AgentInstructions Instructions);

/// <summary>What agents call. There is no user: the pinned certificate is the permission (spec 005, ADR-017).</summary>
public interface IAgentIngress
{
    /// <param name="request">Signed with the key of <paramref name="certificate"/>, which proves that the caller has it. AgentId is not used.</param>
    Task<EnrolledAgent> EnrolAsync(AgentRequest request, string token, byte[] certificate, AgentHost host, CancellationToken ct);

    Task RenewAsync(AgentRequest request, byte[] certificate, CancellationToken ct);

    Task<AgentInstructions> HeartbeatAsync(AgentRequest request, Heartbeat heartbeat, CancellationToken ct);

    Task<AgentSettings> SettingsAsync(AgentRequest request, CancellationToken ct);

    /// <summary>Stores events for processing. Events that were stored before are ignored.</summary>
    Task<EventsAccepted> StoreAsync(AgentRequest request, IReadOnlyList<AgentEvent> events, CancellationToken ct);
}

public sealed class AgentIngress(ITenantSession tenant, TimeProvider time) : IAgentIngress
{
    public static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MaxCertificateLifetime = TimeSpan.FromDays(100);

    /// <summary>So that an agent that did not get the answer to a renewal can still ask again with the old key.</summary>
    private static readonly TimeSpan RenewalOverlap = TimeSpan.FromDays(1);

    public Task<EnrolledAgent> EnrolAsync(AgentRequest request, string token, byte[] certificate, AgentHost host, CancellationToken ct)
    {
        // "organization.secret". The organization only selects the tenant; the hash of the whole text is what counts.
        if (!Guid.TryParseExact(token.Split('.')[0], "N", out var organizationId)) throw InvalidToken();
        var now = time.GetUtcNow();
        var (publicKey, notAfter) = ReadCertificate(certificate, now);
        if (!IsSigned(request, publicKey) || !IsRecent(request, now)) throw Refused();
        var hash = OpaqueToken.Hash(token);

        return tenant.RunAsync(organizationId, async (db, stop) =>
        {
            // One statement, so a token cannot be used twice.
            var used = await db.Set<AgentEnrollmentToken>().Where(t => t.TokenHash == hash && t.UsedAt == null && t.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), stop);
            if (used == 0) throw InvalidToken();
            var assetId = await db.Set<AgentEnrollmentToken>().Where(t => t.TokenHash == hash).Select(t => t.AssetId).SingleAsync(stop);

            var agent = await db.Set<Agent>().SingleOrDefaultAsync(a => a.AssetId == assetId, stop);
            var again = agent is not null;
            if (agent is null)
            {
                agent = new Agent { OrganizationId = organizationId, AssetId = assetId, HostName = host.HostName, Platform = host.Platform, Version = host.Version };
                db.Add(agent);
            }
            else
            {
                // A new installation on the same server: it starts counting again and must report everything.
                await RevokeCertificatesAsync(db, agent.Id, now, stop);
                (agent.HostName, agent.Platform, agent.Version) = (host.HostName, host.Platform, host.Version);
                (agent.LastSequence, agent.ResyncId) = (0, Guid.CreateVersion7());
            }
            (agent.Status, agent.BinarySha256, agent.LastRequestTime, agent.LastHeartbeatAt) = (AgentStatus.Active, host.BinarySha256, request.Time, now);
            db.Add(new AgentCertificate
            {
                OrganizationId = organizationId, AgentId = agent.Id, Thumbprint = SHA256.HashData(certificate), PublicKey = publicKey, NotAfter = notAfter,
            });
            await db.SaveChangesAsync(stop);
            await SignalAsync(db, agent, request.CorrelationId, "agent.enrolled", new { again }, stop);
            return new EnrolledAgent(organizationId, agent.Id);
        }, ct);
    }

    public Task RenewAsync(AgentRequest request, byte[] certificate, CancellationToken ct) =>
        RunAsync(request, async (db, agent, now, stop) =>
        {
            var (publicKey, notAfter) = ReadCertificate(certificate, now);
            var end = now + RenewalOverlap;
            await db.Set<AgentCertificate>().Where(c => c.AgentId == agent.Id && c.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.RevokedAt, end), stop);
            db.Add(new AgentCertificate
            {
                OrganizationId = agent.OrganizationId, AgentId = agent.Id, Thumbprint = SHA256.HashData(certificate), PublicKey = publicKey, NotAfter = notAfter,
            });
            await db.SaveChangesAsync(stop);
            await SignalAsync(db, agent, request.CorrelationId, "agent.certificate_renewed", new { }, stop);
            return true;
        }, ct);

    public Task<AgentInstructions> HeartbeatAsync(AgentRequest request, Heartbeat heartbeat, CancellationToken ct) =>
        RunAsync(request, async (db, agent, now, stop) =>
        {
            var returned = agent.Status == AgentStatus.Silent;
            var replaced = agent.Version == heartbeat.Version && agent.BinarySha256 is not null
                && !agent.BinarySha256.AsSpan().SequenceEqual(heartbeat.BinarySha256 ?? []);
            (agent.Status, agent.LastHeartbeatAt, agent.Version, agent.BinarySha256) = (AgentStatus.Active, now, heartbeat.Version, heartbeat.BinarySha256);
            (agent.QueuedEvents, agent.SkippedFiles) = (heartbeat.QueuedEvents, heartbeat.SkippedFiles);
            if (heartbeat.ResyncDone is { } done && done == agent.ResyncId) agent.ResyncId = null;

            var directories = await db.Set<MonitoredDirectory>().Where(d => d.AgentId == agent.Id).ToListAsync(stop);
            foreach (var report in heartbeat.Directories)
            {
                if (directories.SingleOrDefault(d => d.Id == report.Id) is not { } directory) continue;
                (directory.Status, directory.StatusDetail) = (report.Status, report.Detail);
                var checkedAt = report.CheckedAt > now ? now : report.CheckedAt?.ToUniversalTime();
                if (directory.FirstScanAt is not null && !(checkedAt <= directory.LastScanAt)) directory.LastScanAt = checkedAt ?? directory.LastScanAt;
            }
            await db.SaveChangesAsync(stop);

            if (returned) await SignalAsync(db, agent, request.CorrelationId, "agent.returned", new { }, stop);
            if (replaced)
            {
                await SignalAsync(db, agent, request.CorrelationId, "agent.program_changed", new { version = agent.Version }, stop);
                db.AddMessage(agent.OrganizationId, request.CorrelationId, new AgentSignalled(agent.Id, "program_changed"));
                await db.SaveChangesAsync(stop);
            }
            return Instructions(agent);
        }, ct);

    public Task<AgentSettings> SettingsAsync(AgentRequest request, CancellationToken ct) =>
        RunAsync(request, async (db, agent, _, stop) => new AgentSettings(agent.ConfigVersion,
            [.. (await db.Set<MonitoredDirectory>().Where(d => d.AgentId == agent.Id && d.Enabled).OrderBy(d => d.Path).ToListAsync(stop))
                .Select(d => new AgentDirectory(d.Id, d.Path, d.Exclude))]), ct);

    public Task<EventsAccepted> StoreAsync(AgentRequest request, IReadOnlyList<AgentEvent> events, CancellationToken ct) =>
        RunAsync(request, async (db, agent, _, stop) =>
        {
            var directories = await db.Set<MonitoredDirectory>().Where(d => d.AgentId == agent.Id).Select(d => d.Id).ToListAsync(stop);
            // Of a directory that was never this agent's: refused as a whole, because a correct agent never sends that.
            if (events.Any(e => !directories.Contains(e.DirectoryId))) throw new ValidationException("events", "An event has an unknown directory.");
            for (var i = 1; i < events.Count; i++)
                if (events[i].Sequence != events[i - 1].Sequence + 1) throw new ValidationException("events", "Sequence numbers must follow each other.");

            var fresh = events.Where(e => e.Sequence > agent.LastSequence).ToList();
            if (fresh.Count == 0) return new EventsAccepted(agent.LastSequence, Instructions(agent));
            if (fresh[0].Sequence > agent.LastSequence + 1)
            {
                // Something was lost, or the numbers were tampered with. A full comparison finds what is missing.
                agent.ResyncId ??= Guid.CreateVersion7();
                await SignalAsync(db, agent, request.CorrelationId, "agent.sequence_gap", new { expected = agent.LastSequence + 1, received = fresh[0].Sequence }, stop);
                db.AddMessage(agent.OrganizationId, request.CorrelationId, new AgentSignalled(agent.Id, "sequence_gap"));
            }
            agent.LastSequence = fresh[^1].Sequence;
            db.Add(new AgentEventBatch
            {
                OrganizationId = agent.OrganizationId, AgentId = agent.Id, FirstSequence = fresh[0].Sequence, LastSequence = agent.LastSequence,
                Events = JsonSerializer.Serialize(fresh, JsonSerializerOptions.Web),
            });
            db.AddMessage(agent.OrganizationId, request.CorrelationId, new AgentEventsReceived(agent.Id, fresh[0].Sequence, agent.LastSequence));
            await db.SaveChangesAsync(stop);
            return new EventsAccepted(agent.LastSequence, Instructions(agent));
        }, ct);

    /// <summary>Checks the signature and runs the work, with the agent's row locked, so its requests run one after the other.</summary>
    private async Task<T> RunAsync<T>(
        AgentRequest request, Func<ProtectZDbContext, Agent, DateTimeOffset, CancellationToken, Task<T>> work, CancellationToken ct)
    {
        if (request.OrganizationId == Guid.Empty) throw Refused();
        var now = time.GetUtcNow();
        if (!IsRecent(request, now)) throw new UnauthenticatedException("The time of the request is wrong. Use the Date of this answer.", "agent_clock");
        var replayed = false;
        var result = await tenant.RunAsync(request.OrganizationId, async (db, stop) =>
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM public.agents WHERE id = {request.AgentId} FOR NO KEY UPDATE", stop);
            var agent = await db.Set<Agent>().SingleOrDefaultAsync(a => a.Id == request.AgentId, stop);
            if (agent is null or { Status: AgentStatus.Revoked }) throw Refused();
            var keys = await db.Set<AgentCertificate>()
                .Where(c => c.AgentId == agent.Id && c.NotAfter > now && (c.RevokedAt == null || c.RevokedAt > now)).Select(c => c.PublicKey).ToListAsync(stop);
            if (!keys.Any(k => IsSigned(request, k))) throw Refused();

            if (request.Time <= agent.LastRequestTime)
            {
                // A copy of an earlier request, or a second computer with the same key. Recorded, then refused.
                replayed = true;
                await SignalOnceAnHourAsync(db, agent, request.CorrelationId, "agent.request_repeated", now, stop);
                return default!;
            }
            agent.LastRequestTime = request.Time;
            await db.SaveChangesAsync(stop);
            return await work(db, agent, now, stop);
        }, ct);
        return replayed ? throw new UnauthenticatedException("The request was sent before.", "agent_request_repeated") : result;
    }

    internal static AgentInstructions Instructions(Agent agent) => new(agent.ConfigVersion, agent.ResyncId);

    internal static async Task RevokeCertificatesAsync(ProtectZDbContext db, Guid agentId, DateTimeOffset now, CancellationToken ct) =>
        await db.Set<AgentCertificate>().Where(c => c.AgentId == agentId && (c.RevokedAt == null || c.RevokedAt > now))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.RevokedAt, now), ct);

    private static async Task SignalOnceAnHourAsync(
        ProtectZDbContext db, Agent agent, string correlationId, string action, DateTimeOffset now, CancellationToken ct)
    {
        var since = now.AddHours(-1);
        if (await db.Set<AuditLog>().AnyAsync(a => a.TargetId == agent.Id && a.Action == action && a.CreatedAt > since, ct)) return;
        db.AddMessage(agent.OrganizationId, correlationId, new AgentSignalled(agent.Id, "request_repeated"));
        await SignalAsync(db, agent, correlationId, action, new { }, ct);
    }

    /// <summary>Saves. Nobody is signed in, so the entry has no actor.</summary>
    internal static Task SignalAsync(ProtectZDbContext db, Agent agent, string correlationId, string action, object data, CancellationToken ct)
    {
        db.Add(new AuditLog
        {
            OrganizationId = agent.OrganizationId, ActorType = AuditActorType.System, Action = action, TargetType = "agent", TargetId = agent.Id,
            CorrelationId = correlationId, Data = JsonSerializer.Serialize(data),
        });
        return db.SaveChangesAsync(ct);
    }

    private static bool IsRecent(AgentRequest request, DateTimeOffset now) =>
        Math.Abs(now.ToUnixTimeMilliseconds() - (double)request.Time) <= ClockTolerance.TotalMilliseconds;

    /// <summary>The agent signs the same text.</summary>
    private static bool IsSigned(AgentRequest request, byte[] publicKey)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{request.Method}\n{request.Path}\n{request.Time}\n{Convert.ToHexStringLower(request.BodySha256)}");
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(publicKey, out _);
        try { return key.VerifyData(Encoding.UTF8.GetBytes(text), request.Signature, HashAlgorithmName.SHA256); }
        catch (CryptographicException) { return false; }
    }

    private static (byte[] PublicKey, DateTimeOffset NotAfter) ReadCertificate(byte[] der, DateTimeOffset now)
    {
        try
        {
            using var certificate = X509CertificateLoader.LoadCertificate(der);
            using var key = certificate.GetECDsaPublicKey();
            var end = new DateTimeOffset(certificate.NotAfter.ToUniversalTime());
            if (key is { KeySize: 256 } && end > now && end <= now + MaxCertificateLifetime) return (key.ExportSubjectPublicKeyInfo(), end);
        }
        catch (CryptographicException) { }
        throw new ValidationException("certificate", "Send a device certificate with an ECDSA P-256 key that is valid for at most 100 days.");
    }

    private static UnauthenticatedException InvalidToken() => new("The enrolment token is not valid, has expired or was used.", "invalid_enrollment_token");

    /// <summary>The same for an unknown agent, a revoked one and a wrong signature.</summary>
    private static UnauthenticatedException Refused() => new("The agent is not known, or its certificate is not valid any more.", "agent_refused");
}
