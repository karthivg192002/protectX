using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace protectZ.api.Common;

/// <summary>Accepts a well-formed X-Correlation-Id or generates one; echoes it and adds it to log scope.</summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string Header = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var supplied = context.Request.Headers[Header].ToString();
        var id = IsWellFormed(supplied) ? supplied : Guid.CreateVersion7().ToString("N");
        context.TraceIdentifier = id;

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Header] = id;
            // The API serves only JSON: nothing in a response may run, load other content or be framed (P1-15).
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            return Task.CompletedTask;
        });

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            await next(context);
        }
    }

    // Restrictive on purpose: the value is written to logs and response headers.
    public static bool IsWellFormed(string value) =>
        value.Length is >= 8 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
