using protectZ.application.Common.Messaging;

namespace protectZ.application.Modules.FileIntegrity.Contracts;

/// <summary>Events of an agent were stored and wait to be processed.</summary>
public sealed record AgentEventsReceived(Guid AgentId, long FirstSequence, long LastSequence) : MessageData
{
    public const string Type = "agent.events.received.v1";
    public override string MessageType => Type;
}

/// <summary>Changes in one directory that nobody approved. One message for each processed batch, so a storm of changes is one alert.</summary>
public sealed record ChangesDetected(Guid AlertId, Guid AgentId, Guid DirectoryId, int Unexpected, int Suspicious) : MessageData
{
    public const string Type = "integrity.changes.detected.v1";
    public override string MessageType => Type;
}

/// <summary>An agent stopped sending heartbeats.</summary>
public sealed record AgentSilent(Guid AgentId, DateTimeOffset LastHeartbeatAt) : MessageData
{
    public const string Type = "agent.silent.v1";
    public override string MessageType => Type;
}

/// <summary>A hint that an agent may have been tampered with: program_changed, sequence_gap or request_repeated.</summary>
public sealed record AgentSignalled(Guid AgentId, string Signal) : MessageData
{
    public const string Type = "agent.signalled.v1";
    public override string MessageType => Type;
}
