using protectZ.api;
using protectZ.api.Common;
using protectZ.application.Common.Messaging;
using protectZ.application.Modules.Identity;

var builder = WebApplication.CreateBuilder(args);
builder.AddProtectZ();

var app = builder.Build();
if (args is ["replay-dead-letters", ..])
{
    // For operators; see docs/05-api/03-event-contracts.md.
    if (args is not [_, var consumer] || app.Services.GetService<IDeadLetters>() is not { } deadLetters)
        throw new InvalidOperationException("Usage: replay-dead-letters <consumer>, with ConnectionStrings:RabbitMq configured.");
    Console.WriteLine($"{await deadLetters.ReplayAsync(consumer, CancellationToken.None)} messages replayed");
    return;
}
if (args is ["platform-operator", ..])
{
    // CL-21. With the migrator's login, so that the API itself can never make an operator.
    if (args is not ([_, "list"] or [_, "grant" or "revoke", _]) || app.Configuration.GetConnectionString("Migrator") is not { Length: > 0 } migrator)
        throw new InvalidOperationException(PlatformOperatorCommand.Usage);
    Console.WriteLine(await PlatformOperatorCommand.RunAsync(migrator, args[1], args.Length > 2 ? args[2] : null, CancellationToken.None));
    return;
}
app.UseApi();
app.Run();
