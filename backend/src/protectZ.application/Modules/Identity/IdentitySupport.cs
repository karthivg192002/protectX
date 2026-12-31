using System.Net;
using System.Security.Cryptography;
using System.Text;
using protectZ.domain.Modules.Identity;

namespace protectZ.application.Modules.Identity;

public sealed class IdentityOptions
{
    public bool CheckBreachedPasswords { get; set; } = true;

    /// <summary>
    /// A refused password sign-in takes at least this long. A known account needs a few more database statements than an
    /// unknown one; without this, many requests could measure the difference (review finding R8).
    /// </summary>
    public TimeSpan RefusedSignInTime { get; set; } = TimeSpan.FromMilliseconds(600);

    /// <summary>
    /// Authenticator codes accepted this many 30-second steps before and after the server's time. 1 (default and the only
    /// value allowed outside development) tolerates about 30 seconds between phone and server. Up to 4 in development,
    /// for a computer whose clock is wrong and cannot be corrected, such as one synced to a drifting domain server.
    /// </summary>
    public int TotpClockSteps { get; set; } = 1;
}

/// <summary>Where a request came from, for the session list and the security history.</summary>
public sealed record ClientInfo(IPAddress Ip, string Device, string CorrelationId);

internal static class AuthEvents
{
    public static byte[] EmailHash(string email) => SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant()));

    public static AuthEvent Create(
        AuthEventType type, ClientInfo client, DateTimeOffset now, Guid? userId = null, byte[]? emailHash = null) =>
        new() { Event = type, Ip = client.Ip, CorrelationId = client.CorrelationId, OccurredAt = now, UserId = userId, EmailHash = emailHash };
}
