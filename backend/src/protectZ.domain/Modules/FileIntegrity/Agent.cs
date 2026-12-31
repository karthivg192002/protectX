using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.FileIntegrity;

public enum AgentPlatform { Linux, Windows }

/// <summary>Silent: no heartbeat for a while, so what is known about its files may be out of date.</summary>
public enum AgentStatus { Active, Silent, Revoked }

/// <summary>The program on one server that reports changes of files. One per server asset.</summary>
[Table("agents")]
public sealed class Agent : TenantEntity
{
    public required Guid AssetId { get; init; }
    [MaxLength(255)]
    public required string HostName { get; set; }
    public required AgentPlatform Platform { get; set; }
    [MaxLength(50)]
    public required string Version { get; set; }

    /// <summary>Of the agent's own program file, as it reports it. A change without a new version is a signal.</summary>
    public byte[]? BinarySha256 { get; set; }
    public AgentStatus Status { get; set; } = AgentStatus.Active;
    public DateTimeOffset? LastHeartbeatAt { get; set; }

    /// <summary>Number of the last event that was stored. Lower numbers are repetitions.</summary>
    public long LastSequence { get; set; }

    /// <summary>Time in the agent's last accepted request, in milliseconds. The next one must be later.</summary>
    public long LastRequestTime { get; set; }

    /// <summary>Goes up with every change of its directories.</summary>
    public int ConfigVersion { get; set; } = 1;

    /// <summary>Set to make the agent compare everything. Cleared when it reports the same value back.</summary>
    public Guid? ResyncId { get; set; }

    /// <summary>Events that wait on the server, by the last heartbeat.</summary>
    public int QueuedEvents { get; set; }

    /// <summary>Files it could not read or whose path is too long, by the last heartbeat.</summary>
    public int SkippedFiles { get; set; }
}

[Table("agent_enrollment_tokens")]
public sealed class AgentEnrollmentToken : TenantEntity
{
    public required Guid AssetId { get; init; }

    /// <summary>Hash only. The token itself is never stored.</summary>
    public required byte[] TokenHash { get; init; }
    public required Guid CreatedBy { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>A device certificate. It is pinned at enrolment; there is no certificate authority (ADR-017).</summary>
[Table("agent_certificates")]
public sealed class AgentCertificate : TenantEntity
{
    public required Guid AgentId { get; init; }

    /// <summary>SHA-256 of the certificate.</summary>
    public required byte[] Thumbprint { get; init; }

    /// <summary>SubjectPublicKeyInfo, ECDSA P-256.</summary>
    public required byte[] PublicKey { get; init; }
    public required DateTimeOffset NotAfter { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>
/// Events as the agent sent them, waiting to be processed. The message on the queue holds only the agent's ID, so the
/// events of an agent are processed in order although messages can arrive in any order.
/// </summary>
[Table("agent_event_batches")]
public sealed class AgentEventBatch : AppendOnlyEntity, ITenantOwned
{
    public required Guid OrganizationId { get; init; }
    public required Guid AgentId { get; init; }
    public required long FirstSequence { get; init; }
    public required long LastSequence { get; init; }

    /// <summary>JSON list of events. Emptied after processing.</summary>
    public required string Events { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
}

/// <summary>Refused: not in the list of allowed folders on the server itself. Error: cannot be read.</summary>
public enum DirectoryStatus { Pending, Monitoring, Refused, Error }

[Table("monitored_directories")]
public sealed class MonitoredDirectory : TenantEntity
{
    public const int MaxPerAgent = 20;

    public required Guid AgentId { get; init; }

    /// <summary>Absolute, in the form of the server's operating system. Never changes.</summary>
    [MaxLength(1000)]
    public required string Path { get; init; }

    /// <summary>Patterns that are not monitored at all, such as cache/**.</summary>
    public List<string> Exclude { get; set; } = [];

    /// <summary>Patterns whose files change in normal use. They are reported without an alert.</summary>
    public List<string> Changing { get; set; } = [];
    public bool Enabled { get; set; } = true;
    public DirectoryStatus Status { get; set; } = DirectoryStatus.Pending;
    [MaxLength(300)]
    public string? StatusDetail { get; set; }

    /// <summary>Until then files are only collected, because there is nothing to compare them with.</summary>
    public DateTimeOffset? FirstScanAt { get; set; }
    public DateTimeOffset? LastScanAt { get; set; }
}
