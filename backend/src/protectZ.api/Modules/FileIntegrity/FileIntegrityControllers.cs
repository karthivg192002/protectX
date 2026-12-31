using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.FileIntegrity;
using protectZ.domain.Modules.FileIntegrity;

namespace protectZ.api.Modules.FileIntegrity;

/// <summary>Agents on servers and the directories they watch.</summary>
[ApiController]
[Route("api/v1/agents")]
public sealed class AgentsController(IAgentService agents) : ControllerBase
{
    /// <summary>A token to install the agent on one server. It works once, for 15 minutes, and is shown only now.</summary>
    [HttpPost("enrollment-tokens")]
    public async Task<EnrollmentTokenResponse> CreateToken([OrganizationHeader] Guid organizationId, CreateEnrollmentTokenRequest request, CancellationToken ct)
    {
        var created = await agents.CreateTokenAsync(organizationId, HttpContext.Actor(), request.AssetId, ct);
        return new(created.Token, created.ExpiresAt);
    }

    [HttpGet]
    public async Task<Page<AgentResponse>> List([OrganizationHeader] Guid organizationId, int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        return (await agents.ListAsync(organizationId, HttpContext.Actor(), size, after, ct)).Map(AgentResponse.From);
    }

    [HttpGet("{id:guid}")]
    public async Task<AgentResponse> Get([OrganizationHeader] Guid organizationId, Guid id, CancellationToken ct) =>
        AgentResponse.From(await agents.GetAsync(organizationId, HttpContext.Actor(), id, ct));

    [HttpPost("{id:guid}/revoke")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revoke([OrganizationHeader] Guid organizationId, Guid id, CancellationToken ct)
    {
        await agents.RevokeAsync(organizationId, HttpContext.Actor(), id, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/v1/integrity")]
public sealed class IntegrityController(IAgentService agents, IIntegrityService integrity, IIntegrityOverviewService overview) : ControllerBase
{
    /// <summary>Servers, coverage, open changes and the changes of the last 14 days, for the start page.</summary>
    [HttpGet("overview")]
    public Task<IntegrityOverview> Overview([OrganizationHeader] Guid organizationId, CancellationToken ct) =>
        overview.GetAsync(organizationId, HttpContext.Actor(), ct);

    [HttpPost("directories")]
    public async Task<DirectoryResponse> AddDirectory([OrganizationHeader] Guid organizationId, AddDirectoryRequest request, CancellationToken ct) =>
        DirectoryResponse.From(await agents.AddDirectoryAsync(
            organizationId, HttpContext.Actor(), request.AgentId, request.Path, request.Exclude ?? [], request.Changing ?? [], ct));

    [HttpPatch("directories/{id:guid}")]
    public async Task<DirectoryResponse> UpdateDirectory([OrganizationHeader] Guid organizationId, Guid id, UpdateDirectoryRequest request, CancellationToken ct) =>
        DirectoryResponse.From(await agents.UpdateDirectoryAsync(
            organizationId, HttpContext.Actor(), id, request.Exclude, request.Changing, request.Enabled, ct));

    [HttpGet("directories/{id:guid}/baselines")]
    public async Task<Page<BaselineResponse>> Baselines([OrganizationHeader] Guid organizationId, Guid id, int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        return (await integrity.BaselinesAsync(organizationId, HttpContext.Actor(), id, size, after, ct)).Map(BaselineResponse.From);
    }

    /// <summary>Approves the state of the directory as it is now.</summary>
    [HttpPost("directories/{id:guid}/baselines")]
    public async Task<BaselineResponse> ApproveBaseline([OrganizationHeader] Guid organizationId, Guid id, DecisionRequest request, CancellationToken ct) =>
        BaselineResponse.From(await integrity.ApproveBaselineAsync(organizationId, HttpContext.Actor(), id, request.Reason, ct));

    [HttpGet("changes")]
    public async Task<Page<FileChangeResponse>> Changes(
        [OrganizationHeader] Guid organizationId, Guid? directoryId, string? classification, bool? open, [MaxLength(200), NoControlCharacters] string? search,
        int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        var filter = new ChangeFilter(directoryId, EnumInput.ParseOptional<ChangeClassification>(classification, "classification"), open, search);
        return (await integrity.ChangesAsync(organizationId, HttpContext.Actor(), filter, size, after, ct)).Map(FileChangeResponse.From);
    }

    /// <summary>Makes the state of the file after this change the expected one.</summary>
    [HttpPost("changes/{id:guid}/approve")]
    public async Task<FileChangeResponse> Approve([OrganizationHeader] Guid organizationId, Guid id, DecisionRequest request, CancellationToken ct) =>
        FileChangeResponse.From(await integrity.ApproveChangeAsync(organizationId, HttpContext.Actor(), id, request.Reason, ct));

    [HttpPost("changes/{id:guid}/confirm-malicious")]
    public async Task<FileChangeResponse> ConfirmMalicious([OrganizationHeader] Guid organizationId, Guid id, DecisionRequest request, CancellationToken ct) =>
        FileChangeResponse.From(await integrity.ConfirmMaliciousAsync(organizationId, HttpContext.Actor(), id, request.Reason, ct));
}

public sealed record CreateEnrollmentTokenRequest(Guid AssetId);

public sealed record EnrollmentTokenResponse(string Token, DateTimeOffset ExpiresAt);

/// <param name="Path">Full path on the server. Cannot be changed later.</param>
/// <param name="Exclude">Patterns that are not monitored, such as cache/**.</param>
/// <param name="Changing">Patterns that change in normal use, such as logs/**. They are listed without an alert.</param>
public sealed record AddDirectoryRequest(
    Guid AgentId, [Required, StringLength(1000, MinimumLength = 1), NoControlCharacters] string Path, IReadOnlyList<string>? Exclude, IReadOnlyList<string>? Changing);

public sealed record UpdateDirectoryRequest(IReadOnlyList<string>? Exclude, IReadOnlyList<string>? Changing, bool? Enabled);

/// <param name="Reason">Why, in a few words.</param>
public sealed record DecisionRequest([Required, StringLength(500, MinimumLength = 3), NoControlCharacters] string Reason);

public sealed record DirectoryResponse(
    Guid Id, Guid AgentId, string Path, IReadOnlyList<string> Exclude, IReadOnlyList<string> Changing, bool Enabled, string Status, string? StatusDetail,
    DateTimeOffset? FirstScanAt, DateTimeOffset? LastScanAt, DateTimeOffset CreatedAt)
{
    public static DirectoryResponse From(MonitoredDirectory d) => new(
        d.Id, d.AgentId, d.Path, d.Exclude, d.Changing, d.Enabled, EnumText.ToText(d.Status), d.StatusDetail, d.FirstScanAt, d.LastScanAt, d.CreatedAt);
}

public sealed record AgentResponse(
    Guid Id, Guid AssetId, string AssetName, string HostName, string Platform, string Version, string Status, DateTimeOffset? LastHeartbeatAt, int QueuedEvents,
    int SkippedFiles, bool Resynchronizing, DateTimeOffset CreatedAt, IReadOnlyList<DirectoryResponse> Directories)
{
    public static AgentResponse From(AgentInfo info)
    {
        var a = info.Agent;
        return new(a.Id, a.AssetId, info.AssetName, a.HostName, EnumText.ToText(a.Platform), a.Version, EnumText.ToText(a.Status), a.LastHeartbeatAt, a.QueuedEvents,
            a.SkippedFiles, a.ResyncId is not null, a.CreatedAt, [.. info.Directories.Select(DirectoryResponse.From)]);
    }
}

public sealed record BaselineResponse(
    Guid Id, int Version, string Status, int Files, string Reason, Guid ApprovedBy, string? ApprovedByName, DateTimeOffset ApprovedAt)
{
    public static BaselineResponse From(BaselineInfo info) => new(info.Baseline.Id, info.Baseline.Version, EnumText.ToText(info.Baseline.Status), info.Baseline.Files,
        info.Baseline.Reason, info.Baseline.ApprovedBy, info.ApprovedByName, info.Baseline.ApprovedAt);
}

/// <summary>Null before: the file is new. Null after: it was deleted.</summary>
public sealed record FileStateResponse(string Sha256, long Size, string? Mode, string? Owner);

public sealed record FileChangeResponse(
    Guid Id, Guid AgentId, Guid DirectoryId, string DirectoryPath, string Path, string ChangeType, string Classification, string Reason, bool ChangingPath,
    DateTimeOffset OccurredAt, DateTimeOffset ReceivedAt, FileStateResponse? Before, FileStateResponse? After, string? DecidedByName, DateTimeOffset? DecidedAt,
    string? DecisionNote)
{
    public static FileChangeResponse From(ChangeInfo info)
    {
        var c = info.Change;
        return new(c.Id, c.AgentId, c.DirectoryId, info.DirectoryPath, c.Path, EnumText.ToText(c.ChangeType), EnumText.ToText(c.Classification), c.Reason, c.ChangingPath,
            c.OccurredAt, c.CreatedAt, State(c.OldSha256, c.OldSize, c.OldMode, c.OldOwner), State(c.NewSha256, c.NewSize, c.NewMode, c.NewOwner), info.DecidedByName,
            c.DecidedAt, c.DecisionNote);
    }

    private static FileStateResponse? State(byte[]? hash, long? size, string? mode, string? owner) =>
        hash is null ? null : new(Convert.ToHexStringLower(hash), size ?? 0, mode, owner);
}
