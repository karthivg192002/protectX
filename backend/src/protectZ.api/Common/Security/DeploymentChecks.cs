using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using protectZ.application.Common.Email;

namespace protectZ.api.Common.Security;

/// <summary>Settings found in the P1-15 security review that must hold outside development.</summary>
public static class DeploymentChecks
{
    /// <summary>
    /// Behind the gateway every request comes from the gateway's address, so limits per client address would be shared
    /// by everyone. Only the proxies listed in ForwardedHeaders:KnownProxies (addresses) or KnownNetworks (CIDR) are
    /// trusted to name the client in X-Forwarded-For; with none listed, the header is ignored.
    /// </summary>
    public static IServiceCollection AddForwardedClients(this IServiceCollection services, IConfiguration configuration)
    {
        var proxies = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        var networks = configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [];
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var proxy in proxies) options.KnownProxies.Add(IPAddress.Parse(proxy));
            foreach (var network in networks) options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        });
        return services;
    }

    public static bool HasTrustedProxies(IServiceProvider services)
    {
        var options = services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
        return options.KnownProxies.Count + options.KnownIPNetworks.Count > 0;
    }

    public static IServiceCollection AddProductionChecks(this IServiceCollection services)
    {
        services.AddOptions<WebAppOptions>()
            .Validate(o => o.PublicUrl?.Scheme == Uri.UriSchemeHttps, "Auth:PublicUrl must use https: email links carry sign-in tokens.")
            .ValidateOnStart();
        services.AddOptions<EmailOptions>()
            .Validate(o => string.IsNullOrEmpty(o.PickupDirectory), "Email:PickupDirectory is for development only: its files contain live tokens.")
            .Validate(o => o.RequireTls, "Email:RequireTls must stay on outside development.")
            .ValidateOnStart();
        return services;
    }
}
