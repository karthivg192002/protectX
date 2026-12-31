using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application;
using protectZ.application.Modules.Identity;

namespace protectZ.api;

public static class Composition
{
    /// <summary>All services of the API. Tests use it too, so they run the same setup.</summary>
    public static void AddProtectZ(this WebApplicationBuilder builder)
    {
        builder.Services.AddApplication(builder.Configuration);
        builder.Services.AddApi(builder.Configuration, builder.Environment);
        // Common must not depend on a module, so the Identity module's check is connected here.
        builder.Services.AddSingleton<SessionCheck>(_ => async (services, userId, sessionId, ct) =>
            (await services.GetRequiredService<ISessionService>().FindActiveAsync(userId, sessionId, ct))?.MfaVerified);
        if (!builder.Environment.IsDevelopment())
        {
            builder.Services.AddOptions<IdentityOptions>()
                .Validate(o => o.CheckBreachedPasswords, "Auth:CheckBreachedPasswords must stay on outside development.")
                .Validate(o => o.TotpClockSteps == 1, "Auth:TotpClockSteps must stay 1 outside development.")
                .ValidateOnStart();
        }
    }
}
