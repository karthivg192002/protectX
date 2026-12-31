using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using protectZ.agent;

const string Usage = """
    protectZ agent: reports changes of files to protectZ. It never changes files and runs no commands for protectZ.

      protectZ.agent enrol --server <https address> --allow <folder> [--allow <folder> ...] [--config <file>]
          Asks for the token on the standard input, so that it is not visible in the list of processes.
      protectZ.agent run [--config <file>]
    """;

string? Value(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
var configPath = Value("--config") ?? AgentOptions.DefaultPath;

switch (args.FirstOrDefault())
{
    case "enrol":
    {
        var roots = args.Select((a, i) => (a, i)).Where(x => x.a == "--allow" && x.i + 1 < args.Length).Select(x => Path.GetFullPath(args[x.i + 1])).ToList();
        if (Value("--server") is not { } server || roots.Count == 0) break;
        var options = new AgentOptions { Server = new Uri(server), AllowedRoots = roots, DataDirectory = Value("--data") ?? AgentOptions.DefaultDataDirectory };
        options.Check();
        Console.Write("Enrolment token: ");
        var token = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(token)) break;

        SecretFiles.CreateDirectory(options.DataDirectory);
        using var http = ProtectZClient.CreateHttp();
        using var client = new ProtectZClient(http, options.Server, DeviceIdentity.Create(DateTimeOffset.UtcNow));
        try
        {
            using var identity = await client.EnrolAsync(token, Dns.GetHostName(), AgentWorker.Version, AgentWorker.BinarySha256, default);
            // Numbers start again, and nothing of an earlier agent on this computer is sent.
            EventBacklog.Delete(options.DataDirectory);
            File.Delete(Path.Combine(options.DataDirectory, "state"));
            identity.Save(options.DataDirectory);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(configPath))!);
            await File.WriteAllTextAsync(configPath, JsonSerializer.Serialize(options, AgentOptions.Json));
            Console.WriteLine($"Enrolled as agent {identity.AgentId}. Settings: {configPath}");
            return 0;
        }
        catch (Exception e) when (e is AgentRefusedException or HttpRequestException)
        {
            Console.Error.WriteLine($"Not enrolled: {e.Message}");
            return 1;
        }
    }
    case "run":
    {
        var options = AgentOptions.Load(configPath);
        var identity = DeviceIdentity.Load(options.DataDirectory);
        if (identity is null)
        {
            Console.Error.WriteLine("This agent is not enrolled. Run \"protectZ.agent enrol\" first.");
            return 1;
        }
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddWindowsService(o => o.ServiceName = "protectZ agent").AddSystemd();
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Services.AddSingleton(options).AddSingleton(ProtectZClient.CreateHttp())
            .AddSingleton(s => new ProtectZClient(s.GetRequiredService<HttpClient>(), options.Server, identity))
            .AddSingleton(new EventBacklog(options.DataDirectory, options.MaxQueuedEvents))
            .AddHostedService<AgentWorker>();
        using var host = builder.Build();
        await host.RunAsync();
        return Environment.ExitCode;
    }
    default: break;
}
Console.Error.WriteLine(Usage);
return 1;
