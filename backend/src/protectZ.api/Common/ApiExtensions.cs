using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using protectZ.api.Common.ExceptionHandling;
using protectZ.api.Common.OpenApi;
using protectZ.api.Common.RateLimiting;
using protectZ.api.Common.Security;
using protectZ.application.Common.Security;

namespace protectZ.api.Common;

public static class ApiExtensions
{
    /// <summary>Rate limit policy for endpoints that take credentials or send email.</summary>
    public const string CredentialsPolicy = "credentials";

    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="environment">Host environment.</param>
    /// <param name="requestsPerMinute">Per client address. Limits per user and organization are in RateLimits (<see cref="RequestLimitOptions"/>).</param>
    public static IServiceCollection AddApi(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment, int requestsPerMinute = 300)
    {
        services
            .AddControllers()
            .AddJsonOptions(options =>
            {
                // Formatter messages can contain internal type names, so clients get a generic text instead.
                options.AllowInputFormatterExceptionMessages = false;
                options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            });
        services.AddAccessTokenAuthentication(configuration, environment);
        services.AddDataEncryption(configuration, environment);
        services.AddHealthChecks();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = ctx =>
        {
            var status = ctx.ProblemDetails.Status ?? ctx.HttpContext.Response.StatusCode;
            ctx.ProblemDetails.Extensions["correlationId"] = ctx.HttpContext.TraceIdentifier;
            ctx.ProblemDetails.Extensions.TryAdd("code", CodeFor(status));
            ctx.ProblemDetails.Extensions.Remove("traceId");
            // Model validation reports C# names; clients need the names they sent.
            if (ctx.ProblemDetails is ValidationProblemDetails validation)
                validation.Errors = validation.Errors.ToDictionary(e => JsonPath(e.Key), e => e.Value);
        });
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddApiDescription();
        services.AddForwardedClients(configuration);
        if (!environment.IsDevelopment()) services.AddProductionChecks();

        services.Configure<RequestLimitOptions>(configuration.GetSection("RateLimits"));
        services.AddSingleton<RequestLimits>();
        services.AddSingleton<IOrganizationRequestLimit>(s => s.GetRequiredService<RequestLimits>());

        services.AddSingleton<SharedRateLimits>();
        services.AddRateLimiter();
        services.AddOptions<RateLimiterOptions>().Configure<SharedRateLimits>((options, shared) =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // Slows password guessing and mail flooding; account lockout covers guessing from many addresses.
            options.AddPolicy(CredentialsPolicy, http => shared.PerMinute(
                "credentials", http.Connection.RemoteIpAddress?.ToString() ?? "unknown", configuration.GetValue("Auth:CredentialRequestsPerMinute", 10)));
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                // Behind a proxy, configure trusted forwarded headers or all clients share one bucket.
                shared.PerMinute("address", http.Connection.RemoteIpAddress?.ToString() ?? "unknown", requestsPerMinute));
            options.OnRejected = async (ctx, _) =>
            {
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
                    ctx.HttpContext.Response.Headers.RetryAfter = RequestLimits.Seconds(retry);
                await ctx.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>()
                    .TryWriteAsync(new ProblemDetailsContext
                    {
                        HttpContext = ctx.HttpContext,
                        ProblemDetails = { Status = StatusCodes.Status429TooManyRequests, Title = "Too many requests" },
                    });
            };
        });
        return services;
    }

    public static WebApplication UseApi(this WebApplication app)
    {
        // First, so that limits, logs and sessions see the client's address and not the gateway's. Only with proxies
        // listed: with empty lists the middleware would believe X-Forwarded-For from anyone.
        if (DeploymentChecks.HasTrustedProxies(app.Services)) app.UseForwardedHeaders();
        app.UseMiddleware<CorrelationIdMiddleware>();
        // HTTPS ends at the gateway in production; the header is only sent on HTTPS requests, so development is unaffected.
        if (!app.Environment.IsDevelopment()) app.UseHsts();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseMiddleware<UserRateLimitMiddleware>();
        app.UseAuthorization();
        // Secure by default: an endpoint without [AllowAnonymous] needs a signed-in user.
        app.MapControllers().RequireAuthorization();
        app.MapApiDescription();
        return app;
    }

    private static string JsonPath(string name) => string.Join('.', name.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));

    private static string CodeFor(int status) => status switch
    {
        400 => "validation_failed",
        401 => "unauthenticated",
        403 => "forbidden",
        404 => "not_found",
        405 => "method_not_allowed",
        409 => "conflict",
        412 => "precondition_failed",
        429 => "rate_limited",
        >= 500 => "internal_error",
        _ => "request_failed",
    };
}
