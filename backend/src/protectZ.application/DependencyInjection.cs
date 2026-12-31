using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using protectZ.application.Common.Background;
using protectZ.application.Common.Email;
using protectZ.application.Common.Idempotency;
using protectZ.application.Common.Messaging;
using protectZ.application.Common.Persistence;
using protectZ.application.Common.Security;
using protectZ.application.Modules.Assets;
using protectZ.application.Modules.Assets.Contracts;
using protectZ.application.Modules.FileIntegrity;
using protectZ.application.Modules.FileIntegrity.Contracts;
using protectZ.application.Modules.Identity;
using protectZ.application.Modules.Identity.Contracts;
using protectZ.application.Modules.Notifications;
using protectZ.application.Modules.Organizations;
using protectZ.application.Modules.Organizations.Contracts;
using protectZ.domain.Modules.Identity;
using IdentityOptions = protectZ.application.Modules.Identity.IdentityOptions;

namespace protectZ.application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        // Three roles, three connections: sm_app for tenant data, sm_auth for sign-in, sm_ops for platform jobs.
        services.AddDbContext<ProtectZDbContext>(options => options.UseProtectZDatabase(
            configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Connection string 'Database' is not configured.")));

        services.AddDbContext<AuthDbContext>(options => options.UseProtectZDatabase(
            configuration.GetConnectionString("AuthDatabase")
            ?? throw new InvalidOperationException("Connection string 'AuthDatabase' is not configured.")));

        services.AddDbContext<OpsDbContext>(options => options.UseProtectZDatabase(
            configuration.GetConnectionString("Ops")
            ?? throw new InvalidOperationException("Connection string 'Ops' is not configured.")));

        services.AddSingleton(TimeProvider.System);
        services.AddOptions<EmailOptions>().Bind(configuration.GetSection("Email"))
            .Validate(o => o.IsValid, "Email needs From, and either SmtpHost or PickupDirectory.").ValidateOnStart();
        services.AddSingleton<IEmailSender, EmailSender>();
        services.AddSingleton<IEmailComposer, EmailComposer>();
        services.AddMessaging(configuration);
        services.AddMessageHandler<EmailDelivery>(EmailDelivery.Consumer, EmailRequested.Type);

        services.AddOptions<IdentityOptions>().Bind(configuration.GetSection("Auth"))
            .Validate(o => o.TotpClockSteps is >= 1 and <= 4, "Auth:TotpClockSteps must be 1 to 4.").ValidateOnStart();
        services.AddOptions<WebAppOptions>().Bind(configuration.GetSection("Auth"))
            .Validate(o => o.PublicUrl is { IsAbsoluteUri: true }, "Auth:PublicUrl must be the address of the web application.").ValidateOnStart();
        // PBKDF2-HMAC-SHA512 with the OWASP work factor. Older hashes are upgraded at the next login.
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = 210_000);
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddHttpClient<IBreachedPasswordChecker, BreachedPasswordChecker>(http =>
        {
            http.BaseAddress = new Uri("https://api.pwnedpasswords.com/");
            http.Timeout = TimeSpan.FromSeconds(3);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("breached-password-check");
            http.DefaultRequestHeaders.Add("Add-Padding", "true");
        });
        services.AddScoped<IRegistrationService, RegistrationService>();
        services.AddScoped<ISessionService, SessionService>();
        services.AddScoped<IMfaService, MfaService>();
        services.AddScoped<IPasswordResetService, PasswordResetService>();
        services.AddScoped<IAccountUnlockService, AccountUnlockService>();
        services.AddScoped<IPlatformAccess, PlatformAccess>();
        services.AddOptions<UserQuotaOptions>().Bind(configuration.GetSection("Quotas"))
            .Validate(o => o.OrganizationsPerDay > 0 && o.InvitationsPerHour > 0, "Quotas must be positive.").ValidateOnStart();
        services.AddScoped<IUserQuota, UserQuota>();
        services.AddSingleton<IdentityCleanup>();
        services.AddHostedService(s => s.GetRequiredService<IdentityCleanup>());
        services.AddScoped<IPlatformUserService, PlatformUserService>();
        services.AddScoped<IPlatformOrganizationService, PlatformOrganizationService>();

        services.AddSingleton<BackgroundWork>();
        services.AddSingleton<IBackgroundWork>(s => s.GetRequiredService<BackgroundWork>());
        services.AddHostedService(s => s.GetRequiredService<BackgroundWork>());

        services.AddScoped<ITenantSession, TenantSession>();
        services.AddScoped<IAuthLookup, AuthLookup>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddSingleton<IMembershipService, MembershipService>();
        services.AddScoped<IdempotencyContext>();
        services.TryAddSingleton<IOrganizationRequestLimit, NoOrganizationRequestLimit>();
        services.AddScoped<IOrganizationSession, OrganizationSession>();
        services.AddScoped<IOrganizationService, OrganizationService>();
        services.AddScoped<IMemberService, MemberService>();
        services.AddScoped<IInvitationService, InvitationService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.Configure<AuditCheckpointOptions>(configuration.GetSection("Audit"));
        services.AddSingleton<AuditCheckpoints>();
        services.AddHostedService(s => s.GetRequiredService<AuditCheckpoints>());
        services.AddScoped<IAssetService, AssetService>();
        services.AddScoped<IAssetOverviewService, AssetOverviewService>();

        services.AddSingleton<IAssetDirectory, AssetDirectory>();
        services.AddSingleton<IMemberDirectory, MemberDirectory>();
        services.AddScoped<IOrganizationList, OrganizationList>();
        services.AddScoped<IAgentIngress, AgentIngress>();
        services.AddScoped<IAgentService, AgentService>();
        services.AddScoped<IIntegrityService, IntegrityService>();
        services.AddScoped<IIntegrityOverviewService, IntegrityOverviewService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddMessageHandler<ChangeProcessor>(ChangeProcessor.Consumer, AgentEventsReceived.Type);
        services.AddMessageHandler<AlertSender>(AlertSender.Consumer, ChangesDetected.Type, AgentSilent.Type, AgentSignalled.Type);
        services.AddSingleton<AgentMonitor>();
        services.AddHostedService(s => s.GetRequiredService<AgentMonitor>());
        return services;
    }

    private static void AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var address = configuration.GetConnectionString("RabbitMq");
        services.AddOptions<MessagingOptions>().Bind(configuration.GetSection("Messaging"))
            .Validate<IHostEnvironment>((_, environment) => environment.IsDevelopment()
                    || (Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "amqps"),
                "ConnectionStrings:RabbitMq must be the amqps:// address of the message broker.").ValidateOnStart();

        services.AddSingleton<IMessageProcessor, MessageProcessor>();
        services.AddSingleton<OutboxRelay>();
        services.AddSingleton<IOutboxRelay>(s => s.GetRequiredService<OutboxRelay>());
        services.AddHostedService(s => s.GetRequiredService<OutboxRelay>());
        if (string.IsNullOrEmpty(address))
        {
            services.AddSingleton<IMessageTransport, DirectTransport>();
            return;
        }
        services.AddSingleton(new RabbitMqAddress(new Uri(address)));
        services.AddSingleton<IMessageTransport, RabbitMqTransport>();
        services.AddSingleton<IDeadLetters, DeadLetters>();
        services.AddHostedService<RabbitMqConsumers>();
    }
}
