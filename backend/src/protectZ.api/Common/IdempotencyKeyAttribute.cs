using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc.Filters;
using protectZ.application.Common.Idempotency;
using protectZ.domain.Common.Exceptions;

namespace protectZ.api.Common;

/// <summary>
/// The endpoint needs an Idempotency-Key header. A repeated request with the same key, path and body gets the result of
/// the first one and changes nothing; the same key with another request gets 409. The key is stored by the organization
/// session in the transaction of the change, so the endpoint must do its work through IOrganizationSession; otherwise
/// the request fails, which tests notice. Keys last 24 hours and belong to one user in one organization.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotencyKeyAttribute : Attribute, IAsyncResourceFilter, IAsyncActionFilter
{
    public const string Header = "Idempotency-Key";

    /// <summary>Set to true on a response that repeats an earlier result.</summary>
    public const string ReplayedHeader = "Idempotent-Replayed";

    public const int MaxLength = 255;

    // Before model binding, which reads the body.
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        var key = Parse(http.Request.Headers[Header].ToString());
        var route = $"{http.Request.Method} {http.Request.Path.Value?.ToLowerInvariant()}";

        http.Request.EnableBuffering();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(route + "\n"));
        var buffer = new byte[8192];
        int read;
        while ((read = await http.Request.Body.ReadAsync(buffer, http.RequestAborted)) > 0) hash.AppendData(buffer, 0, read);
        http.Request.Body.Position = 0;

        var idempotency = http.RequestServices.GetRequiredService<IdempotencyContext>();
        idempotency.Request = new IdempotentRequest(key, route, hash.GetHashAndReset());
        http.Response.OnStarting(() =>
        {
            if (idempotency.Replayed) http.Response.Headers[ReplayedHeader] = "true";
            return Task.CompletedTask;
        });
        await next();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception is null && !context.HttpContext.RequestServices.GetRequiredService<IdempotencyContext>().Used)
            throw new InvalidOperationException(
                $"{context.ActionDescriptor.DisplayName} needs an Idempotency-Key but did not do its work in an organization session.");
    }

    /// <summary>Visible ASCII, at most 255 characters. Quotes of a structured header string are removed.</summary>
    private static string Parse(string value)
    {
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
        if (value.Length == 0)
            throw new ValidationException(Header, $"Send an {Header} header, such as a new UUID for each operation, and the same value when you repeat it.");
        if (value.Length > MaxLength || value.Any(c => c is < '!' or > '~'))
            throw new ValidationException(Header, $"Use at most {MaxLength} visible ASCII characters.");
        return value;
    }
}
