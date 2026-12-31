using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.AspNetCore.Mvc;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.Identity;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.domain.Modules.Identity;

namespace protectZ.api.Modules.Identity;

/// <summary>User administration for platform operators (CL-21). Every action first checks the operator right and MFA.</summary>
[ApiController]
[Route("api/v1/platform")]
public sealed class PlatformController(IPlatformAccess access, IPlatformUserService users) : ControllerBase
{
    [HttpGet("users")]
    public async Task<Page<PlatformUserResponse>> Users([MaxLength(100), NoControlCharacters] string? search, string? status, int? limit, string? cursor, CancellationToken ct)
    {
        await Require(ct);
        var (size, after) = Paging.Parse(limit, cursor);
        var page = await users.ListAsync(search, EnumInput.ParseOptional<UserStatus>(status, "status"), size, after, ct);
        return page.Map(PlatformUserResponse.From);
    }

    [HttpPost("users/{id:guid}/disable")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Disable(Guid id, PlatformActionRequest request, CancellationToken ct) =>
        Act(() => users.DisableAsync(User.UserId(), id, request.Reason, Client(), ct), ct);

    [HttpPost("users/{id:guid}/enable")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Enable(Guid id, PlatformActionRequest request, CancellationToken ct) =>
        Act(() => users.EnableAsync(User.UserId(), id, request.Reason, Client(), ct), ct);

    [HttpPost("users/{id:guid}/unlock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Unlock(Guid id, PlatformActionRequest request, CancellationToken ct) =>
        Act(() => users.UnlockAsync(User.UserId(), id, request.Reason, Client(), ct), ct);

    [HttpPost("users/{id:guid}/end-sessions")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> EndSessions(Guid id, PlatformActionRequest request, CancellationToken ct) =>
        Act(() => users.EndSessionsAsync(User.UserId(), id, request.Reason, Client(), ct), ct);

    /// <summary>For a user who lost the authenticator and the recovery codes. Check first who is asking.</summary>
    [HttpPost("users/{id:guid}/reset-mfa")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> ResetMfa(Guid id, PlatformActionRequest request, CancellationToken ct) =>
        Act(() => users.ResetMfaAsync(User.UserId(), id, request.Reason, Client(), ct), ct);

    /// <summary>What platform operators did, newest first.</summary>
    [HttpGet("activity")]
    public async Task<Page<PlatformActivityResponse>> Activity(int? limit, string? cursor, CancellationToken ct)
    {
        await Require(ct);
        var (size, after) = Paging.Parse(limit, cursor);
        return (await users.ActivityAsync(size, after, ct)).Map(PlatformActivityResponse.From);
    }

    private Task Require(CancellationToken ct) => access.RequireOperatorAsync(User.UserId(), User.SessionId(), ct);

    private async Task<IActionResult> Act(Func<Task> action, CancellationToken ct)
    {
        await Require(ct);
        await action();
        return NoContent();
    }

    private ClientInfo Client()
    {
        var device = Request.Headers.UserAgent.ToString();
        return new(HttpContext.Connection.RemoteIpAddress ?? IPAddress.None, device.Length > 200 ? device[..200] : device, HttpContext.TraceIdentifier);
    }
}

/// <param name="Reason">Why, in a few words. Recorded in the platform activity.</param>
public sealed record PlatformActionRequest([Required, MinLength(3), MaxLength(500), NoControlCharacters] string Reason);

public sealed record PlatformUserResponse(
    Guid Id, string Email, string DisplayName, string Status, DateTimeOffset CreatedAt, DateTimeOffset? EmailVerifiedAt, bool MfaEnabled,
    DateTimeOffset? LockedUntil, int LockedAddresses, DateTimeOffset? LastSignInAt, bool PlatformOperator)
{
    public static PlatformUserResponse From(PlatformUser u) => new(
        u.Id, u.Email, u.DisplayName, EnumText.ToText(u.Status), u.CreatedAt, u.EmailVerifiedAt, u.MfaEnabled, u.LockedUntil, u.LockedAddresses,
        u.LastSignInAt, u.PlatformOperator);
}

public sealed record PlatformActivityResponse(
    Guid Id, DateTimeOffset OccurredAt, Guid? ActorId, string? ActorEmail, string Action, Guid? TargetUserId, string? TargetEmail, string Reason, string? Ip)
{
    public static PlatformActivityResponse From(PlatformActivity a) => new(
        a.Id, a.OccurredAt, a.ActorId, a.ActorEmail, EnumText.ToText(a.Action), a.TargetUserId, a.TargetEmail, a.Reason, a.Ip);
}
