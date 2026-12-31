using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace protectZ.application.Modules.Identity;

public interface IBreachedPasswordChecker
{
    Task<bool> IsBreachedAsync(string password, CancellationToken ct);
}

/// <summary>
/// Have I Been Pwned range search. Only the first 5 characters of the SHA-1 hash leave the server, never the password.
/// If the service cannot be reached the password is accepted, so that its outage does not stop registration.
/// </summary>
public sealed partial class BreachedPasswordChecker(
    HttpClient http, IOptions<IdentityOptions> options, ILogger<BreachedPasswordChecker> logger) : IBreachedPasswordChecker
{
    public async Task<bool> IsBreachedAsync(string password, CancellationToken ct)
    {
        if (!options.Value.CheckBreachedPasswords) return false;
#pragma warning disable CA5350 // The service is defined on SHA-1. It is not used for storage.
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
#pragma warning restore CA5350
        try
        {
            var lines = await http.GetStringAsync(new Uri($"range/{hash[..5]}", UriKind.Relative), ct);
            // "SUFFIX:COUNT" per line. Padding rows have count 0.
            return lines.Split('\n').Select(l => l.Trim().Split(':'))
                .Any(p => p.Length == 2 && p[0] == hash[5..] && p[1] != "0");
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            LogUnavailable(e);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Breached-password check unavailable; password accepted unchecked")]
    private partial void LogUnavailable(Exception exception);
}
