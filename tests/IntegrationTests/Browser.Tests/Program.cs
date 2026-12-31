using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using protectZ.application.Common.Email;
using protectZ.application.Modules.Identity;

// Run through scripts/test-database.sh Browser.Tests. The real API on the throwaway database, then the Playwright
// journeys of frontend/e2e against the Angular dev server, which proxies to this API (P1-13, AC-084).
// Emails are written as .eml files for the tests to read, and sent within a fraction of a second.
var root = FindRepository();
var web = Path.Combine(root, "frontend");
var mail = Directory.CreateTempSubdirectory("protectz-e2e-mail").FullName;
// Safari's engine refuses Secure cookies on http, also for localhost; the other browsers accept them there.
var WebUrl = Environment.GetEnvironmentVariable("PROTECTZ_E2E_BROWSER") == "webkit" ? "https://localhost:4300" : "http://localhost:4300";
try
{
    await using var api = await TestApi.StartAsync(
        new()
        {
            ["Auth:PublicUrl"] = WebUrl + "/",
            ["Email:PickupDirectory"] = mail,
            ["Messaging:PollInterval"] = "00:00:00.200",
        },
        services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IEmailSender, EmailSender>());
            // The API's warnings and errors, next to Playwright's output.
            services.AddLogging(b => b.AddSimpleConsole(o => o.SingleLine = true).SetMinimumLevel(LogLevel.Warning));
        });

    // The platform journey registers this address; it becomes an operator as soon as it is active, as an owner would
    // do from the command line (CL-21).
    var operatorEmail = $"operator-{Guid.NewGuid():N}@e2e.example";
    using var stop = new CancellationTokenSource();
    var granting = Task.Run(async () =>
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await PlatformOperatorCommand.RunAsync(TestApi.Connection("migrator"), "grant", operatorEmail, stop.Token);
                return;
            }
            catch (InvalidOperationException) { } // Not registered or not confirmed yet.
            await Task.Delay(200, stop.Token).ContinueWith(_ => { });
        }
    });

    // Through node rather than a shell, so arguments reach Playwright unchanged on every system.
    var playwright = new ProcessStartInfo("node")
    {
        WorkingDirectory = web,
        Environment =
        {
            ["PROTECTZ_API"] = api.Url, ["PROTECTZ_WEB"] = WebUrl, ["PROTECTZ_MAIL_DIR"] = mail, ["PROTECTZ_E2E_OPERATOR"] = operatorEmail,
            ["PROTECTZ_E2E_AGENT"] = Path.Combine(FindRepository(), "agent", "protectZ.agent", Path.GetRelativePath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."), AppContext.BaseDirectory), "protectZ.agent.dll"),
            ["CI"] = "1", // No interactive report server at the end.
        },
    };
    foreach (var arg in new[] { Path.Combine("node_modules", "@playwright", "test", "cli.js"), "test" }.Concat(args).Concat(Extra()))
        playwright.ArgumentList.Add(arg);
    using var process = Process.Start(playwright)!;
    await process.WaitForExitAsync();
    await stop.CancelAsync();
    await granting;
    Check.That(process.ExitCode == 0, $"Playwright journeys passed (exit code {process.ExitCode}); see the output above");
    if (process.ExitCode != 0)
    {
        // Emails that did not arrive are the usual question; show what still waits in the outbox.
        await using var connection = new Npgsql.NpgsqlConnection(TestApi.Connection("migrator"));
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "select message_type, occurred_at, published_at from outbox_messages order by id desc limit 15", connection);
        await using var reader = await command.ExecuteReaderAsync();
        Console.WriteLine("Newest outbox messages (type, occurred, published):");
        while (await reader.ReadAsync())
            Console.WriteLine($"  {reader.GetString(0)} {reader.GetDateTime(1):HH:mm:ss.fff} {(reader.IsDBNull(2) ? "WAITING" : reader.GetDateTime(2).ToString("HH:mm:ss.fff"))}");
        Console.WriteLine($"Pickup folder, now {DateTime.UtcNow:HH:mm:ss.fff} UTC:");
        foreach (var file in new DirectoryInfo(mail).GetFiles().OrderBy(f => f.LastWriteTimeUtc))
        {
            var head = File.ReadLines(file.FullName).TakeWhile(l => l.Length > 0).Where(l => l.StartsWith("To:", StringComparison.Ordinal) || l.StartsWith("Subject:", StringComparison.Ordinal));
            Console.WriteLine($"  {file.LastWriteTimeUtc:HH:mm:ss.fff} {file.Length,6} {string.Join(" | ", head)}");
        }
    }
}
finally
{
    Directory.Delete(mail, true);
}
return Check.Summary("Browser");

// Such as PROTECTZ_E2E_ARGS="-g forgotten", to run some journeys only.
static string[] Extra() => (Environment.GetEnvironmentVariable("PROTECTZ_E2E_ARGS") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);

static string FindRepository()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "global.json")) && Directory.Exists(Path.Combine(dir.FullName, "frontend"))) return dir.FullName;
    throw new InvalidOperationException("Repository root not found.");
}
