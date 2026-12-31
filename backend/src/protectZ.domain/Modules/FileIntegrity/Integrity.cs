using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using protectZ.domain.Common.Entities;

namespace protectZ.domain.Modules.FileIntegrity;

/// <summary>The state of a file now, by the last report. A deleted file has no row.</summary>
[Table("monitored_files")]
public sealed class MonitoredFile : TenantEntity
{
    public required Guid DirectoryId { get; init; }

    /// <summary>Relative to the directory, with "/" on every platform.</summary>
    public required string Path { get; init; }
    public required byte[] Sha256 { get; set; }
    public required long Size { get; set; }
    [MaxLength(20)]
    public string? Mode { get; set; }
    [MaxLength(200)]
    public string? Owner { get; set; }

    /// <summary>The last full comparison in which it was seen. Files that are not seen in one were deleted.</summary>
    public Guid? LastScanId { get; set; }
}

public enum BaselineStatus { Trusted, Superseded }

/// <summary>An approved state of a directory. Only the status ever changes, when a newer one takes its place.</summary>
[Table("integrity_baselines")]
public sealed class IntegrityBaseline : TenantEntity
{
    public required Guid DirectoryId { get; init; }
    public required int Version { get; init; }
    public BaselineStatus Status { get; set; } = BaselineStatus.Trusted;
    public required Guid ApprovedBy { get; init; }
    public required DateTimeOffset ApprovedAt { get; init; }
    [MaxLength(500)]
    public required string Reason { get; init; }
    public required int Files { get; init; }
}

[Table("integrity_baseline_files")]
public sealed class IntegrityBaselineFile : AppendOnlyEntity, ITenantOwned
{
    public required Guid OrganizationId { get; init; }
    public required Guid BaselineId { get; init; }
    public required string Path { get; init; }
    public required byte[] Sha256 { get; init; }
    public required long Size { get; init; }
    [MaxLength(20)]
    public string? Mode { get; init; }
    [MaxLength(200)]
    public string? Owner { get; init; }
}

public enum FileChangeType { Created, Modified, Metadata, Deleted }

public enum ChangeClassification { Approved, Unexpected, Suspicious, ConfirmedMalicious }

/// <summary>A change of one file. Only the classification changes later, when someone decides.</summary>
[Table("file_change_events")]
public sealed class FileChangeEvent : TenantEntity
{
    public required Guid AgentId { get; init; }
    public required Guid DirectoryId { get; init; }

    /// <summary>Number of the agent's event it was found with.</summary>
    public required long Sequence { get; init; }
    public required string Path { get; init; }
    public required FileChangeType ChangeType { get; init; }
    public required ChangeClassification Classification { get; set; }

    /// <summary>Such as no_baseline, not_in_baseline or the name of a rule.</summary>
    [MaxLength(50)]
    public required string Reason { get; set; }

    /// <summary>In a path that changes in normal use.</summary>
    public required bool ChangingPath { get; init; }

    /// <summary>By the clock of the server, which is not trusted. CreatedAt is ours.</summary>
    public required DateTimeOffset OccurredAt { get; init; }
    public byte[]? OldSha256 { get; init; }
    public byte[]? NewSha256 { get; init; }
    public long? OldSize { get; init; }
    public long? NewSize { get; init; }
    [MaxLength(20)]
    public string? OldMode { get; init; }
    [MaxLength(20)]
    public string? NewMode { get; init; }
    [MaxLength(200)]
    public string? OldOwner { get; init; }
    [MaxLength(200)]
    public string? NewOwner { get; init; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    [MaxLength(500)]
    public string? DecisionNote { get; set; }
}

/// <summary>Makes the state of one file the expected one until the next baseline. Without a hash: that it is gone.</summary>
[Table("file_approvals")]
public sealed class FileApproval : AppendOnlyEntity, ITenantOwned
{
    public required Guid OrganizationId { get; init; }
    public required Guid ChangeId { get; init; }
    public required Guid DirectoryId { get; init; }
    public required string Path { get; init; }
    public byte[]? Sha256 { get; init; }
    [MaxLength(20)]
    public string? Mode { get; init; }
    [MaxLength(200)]
    public string? Owner { get; init; }
    public required Guid ApprovedBy { get; init; }
}
