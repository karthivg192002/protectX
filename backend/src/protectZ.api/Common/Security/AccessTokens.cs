using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using protectZ.application.Common.Security;

namespace protectZ.api.Common.Security;

public sealed class AccessTokenOptions
{
    /// <summary>Base64, at least 32 random bytes. Create one with: openssl rand -base64 32</summary>
    public string SigningKey { get; set; } = "";
    public string Issuer { get; set; } = "protectz";
    public string Audience { get; set; } = "protectz-api";

    internal SymmetricSecurityKey Key => new(Convert.FromBase64String(SigningKey));

    internal bool HasValidKey()
    {
        var buffer = new byte[SigningKey.Length];
        return Convert.TryFromBase64String(SigningKey, buffer, out var length) && length >= 32;
    }
}

public interface IAccessTokenIssuer
{
    (string Token, int ExpiresInSeconds) Issue(Guid userId, Guid sessionId);
}

/// <summary>Short-lived JWT that names the user and session only. Permissions are read from the database, not from the token.</summary>
public sealed class AccessTokenIssuer(IOptions<AccessTokenOptions> options, TimeProvider time) : IAccessTokenIssuer
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public (string Token, int ExpiresInSeconds) Issue(Guid userId, Guid sessionId)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Value.Issuer,
            Audience = options.Value.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + Lifetime,
            Subject = new ClaimsIdentity([new(JwtRegisteredClaimNames.Sub, userId.ToString()), new(JwtRegisteredClaimNames.Sid, sessionId.ToString())]),
            SigningCredentials = new SigningCredentials(options.Value.Key, SecurityAlgorithms.HmacSha256),
        });
        return (token, (int)Lifetime.TotalSeconds);
    }
}

/// <summary>
/// Looks up the session behind a valid token: null if it has ended, otherwise whether it passed MFA. Implemented by the
/// Identity module.
/// </summary>
public delegate Task<bool?> SessionCheck(IServiceProvider services, Guid userId, Guid sessionId, CancellationToken ct);

public static class AccessTokenExtensions
{
    private static readonly object ActorKey = new();

    /// <summary>The signed-in user. Only for endpoints that require sign-in.</summary>
    public static Actor Actor(this HttpContext context) => (Actor)context.Items[ActorKey]!;

    public static IServiceCollection AddAccessTokenAuthentication(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<AccessTokenOptions>().Bind(configuration.GetSection("Auth"))
            .PostConfigure(options =>
            {
                // Development only: tokens then stop working when the API restarts.
                if (options.SigningKey.Length == 0 && environment.IsDevelopment())
                    options.SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            })
            .Validate(o => o.HasValidKey(), "Auth:SigningKey must be base64 of at least 32 random bytes.").ValidateOnStart();
        services.AddSingleton<IAccessTokenIssuer, AccessTokenIssuer>();

        services.AddAuthorization();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AccessTokenOptions>>((jwt, token) =>
            {
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = token.Value.Issuer,
                    ValidAudience = token.Value.Audience,
                    IssuerSigningKey = token.Value.Key,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var check = context.HttpContext.RequestServices.GetRequiredService<SessionCheck>();
                        var mfaVerified = await check(context.HttpContext.RequestServices, context.Principal!.UserId(),
                            context.Principal!.SessionId(), context.HttpContext.RequestAborted);
                        if (mfaVerified is null) context.Fail("The session has ended.");
                        // From the database, never from the token: it can change while the token is valid.
                        else context.HttpContext.Items[ActorKey] = new Actor(
                            context.Principal!.UserId(), mfaVerified.Value, context.HttpContext.TraceIdentifier);
                    },
                };
            });
        return services;
    }

    public static Guid UserId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    public static Guid SessionId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(JwtRegisteredClaimNames.Sid)!);
}
