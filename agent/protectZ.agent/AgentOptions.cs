using System.Text.Json;

namespace protectZ.agent;

/// <summary>
/// The configuration file on the server. Only an administrator of the server can change it, so the list of folders is
/// their consent: protectZ cannot make the agent read anything else.
/// </summary>
public sealed record AgentOptions
{
    /// <summary>Address of protectZ, such as https://app.example.com.</summary>
    public required Uri Server { get; init; }

    /// <summary>Folders that may be monitored, with everything below them.</summary>
    public required IReadOnlyList<string> AllowedRoots { get; init; }

    /// <summary>For the key, the state and the queue. Readable by the agent's account only.</summary>
    public required string DataDirectory { get; init; }

    /// <summary>Events that may wait. More of them are replaced by a full comparison later.</summary>
    public int MaxQueuedEvents { get; init; } = 200_000;
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>How often every file is read again, to find what the watcher missed.</summary>
    public TimeSpan CompareInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>How long a file must be quiet before it is read.</summary>
    public TimeSpan Quiet { get; init; } = TimeSpan.FromSeconds(1);

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string DefaultPath => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "protectZ", "agent.json") : "/etc/protectz/agent.json";

    public static string DefaultDataDirectory => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "protectZ", "data") : "/var/lib/protectz";

    public static AgentOptions Load(string path)
    {
        var options = JsonSerializer.Deserialize<AgentOptions>(File.ReadAllText(path), Json) ?? throw new InvalidDataException($"{path} is empty.");
        options.Check();
        return options;
    }

    public void Check()
    {
        // Signed requests prove who sends them; only HTTPS proves who answers.
        if (Server.Scheme != Uri.UriSchemeHttps && !Server.IsLoopback) throw new InvalidDataException("The server address must use https.");
        if (AllowedRoots.Count == 0 || AllowedRoots.Any(r => !Path.IsPathFullyQualified(r))) throw new InvalidDataException("allowedRoots needs at least one full path.");
    }
}
