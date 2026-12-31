using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common;
using protectZ.application.Modules.Identity;
using protectZ.domain.Common.Exceptions;

namespace protectZ.api.Modules.Identity;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(
    IRegistrationService registration, ISessionService sessions, IMfaService mfa, IPasswordResetService passwords,
    IAccountUnlockService unlock, IAccessTokenIssuer accessTokens) : ControllerBase
{
    /// <summary>The __Secure- prefix makes browsers reject the cookie if it was not set over a secure connection.</summary>
    public const string RefreshCookie = "__Secure-protectz-refresh";
    private const string CookiePath = "/api/v1/auth";

    [HttpPost("register"), AllowAnonymous, EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        await registration.RegisterAsync(request.Email, request.Password, request.DisplayName, Client(), ct);
        return Accepted();
    }

    [HttpPost("verify-email"), AllowAnonymous, EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request, CancellationToken ct)
    {
        await registration.VerifyEmailAsync(request.Token, request.Password, Client(), ct);
        return NoContent();
    }

    [HttpPost("login"), AllowAnonymous, EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<MfaRequiredResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await sessions.LoginAsync(request.Email, request.Password, Client(), ct);
        return Ok(result.SignIn is { } signIn ? SignedIn(signIn) : new MfaRequiredResponse(result.MfaChallenge!));
    }

    [HttpPost("mfa/verify"), AllowAnonymous, EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    public async Task<TokenResponse> VerifyMfa(MfaVerifyRequest request, CancellationToken ct) =>
        SignedIn(await mfa.VerifyAsync(request.ChallengeId, request.Code, Client(), ct));

    [HttpPost("mfa/enrol"), EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    public async Task<MfaEnrolResponse> EnrolMfa(MfaEnrolRequest request, CancellationToken ct)
    {
        var enrolment = await mfa.EnrolAsync(User.UserId(), User.SessionId(), request.Password, Client(), ct);
        return new(enrolment.Secret, enrolment.Uri);
    }

    [HttpPost("mfa/confirm"), EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    public async Task<MfaConfirmResponse> ConfirmMfa(MfaConfirmRequest request, CancellationToken ct) =>
        new(await mfa.ConfirmAsync(User.UserId(), User.SessionId(), request.Code, Client(), ct));

    [HttpPost("mfa/disable"), EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DisableMfa(MfaDisableRequest request, CancellationToken ct)
    {
        await mfa.DisableAsync(User.UserId(), User.SessionId(), request.Password, request.Code, Client(), ct);
        return NoContent();
    }

    [HttpPost("password/forgot"), AllowAnonymous, EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public IActionResult ForgotPassword(ForgotPasswordRequest request)
    {
        passwords.RequestReset(request.Email, Client());
        return Accepted();
    }

    [HttpPost("password/reset"), AllowAnonymous, EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        await passwords.ResetAsync(request.Token, request.Password, Client(), ct);
        return NoContent();
    }

    /// <summary>Ends the locks of an account with the link from the "sign-in was paused" email. It does not sign in.</summary>
    [HttpPost("unlock"), AllowAnonymous, EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unlock(UnlockRequest request, CancellationToken ct)
    {
        await unlock.UnlockAsync(request.Token, Client(), ct);
        return NoContent();
    }

    [HttpPost("refresh"), AllowAnonymous, RequireCsrfHeader]
    public async Task<TokenResponse> Refresh(CancellationToken ct)
    {
        var token = Request.Cookies[RefreshCookie] ?? throw new UnauthenticatedException("Sign in again.", "invalid_refresh_token");
        return SignedIn(await sessions.RefreshAsync(token, Client(), ct));
    }

    [HttpPost("logout"), AllowAnonymous, RequireCsrfHeader]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (Request.Cookies[RefreshCookie] is { } token) await sessions.LogoutAsync(token, Client(), ct);
        Response.Cookies.Delete(RefreshCookie, Cookie(null));
        return NoContent();
    }

    [HttpGet("me")]
    public Task<CurrentUser> Me(CancellationToken ct) => sessions.GetCurrentAsync(User.UserId(), User.SessionId(), ct);

    [HttpGet("sessions")]
    public async Task<Page<SessionResponse>> List(int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        var page = await sessions.ListAsync(User.UserId(), size, after, ct);
        var current = User.SessionId();
        return page.Map(s => new SessionResponse(s.Id, s.Device, s.Ip, s.CreatedAt, s.ExpiresAt, s.Id == current));
    }

    [HttpDelete("sessions/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken ct)
    {
        await sessions.RevokeAsync(User.UserId(), id, Client(), ct);
        return NoContent();
    }

    private TokenResponse SignedIn(SignIn signIn)
    {
        Response.Cookies.Append(RefreshCookie, signIn.RefreshToken, Cookie(signIn.RefreshExpiresAt));
        var (token, seconds) = accessTokens.Issue(signIn.UserId, signIn.SessionId);
        return new(token, "Bearer", seconds);
    }

    private static CookieOptions Cookie(DateTimeOffset? expires) => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = CookiePath, Expires = expires, IsEssential = true,
    };

    private ClientInfo Client()
    {
        var device = Request.Headers.UserAgent.ToString();
        return new(HttpContext.Connection.RemoteIpAddress ?? IPAddress.None, device.Length > 200 ? device[..200] : device, HttpContext.TraceIdentifier);
    }
}
