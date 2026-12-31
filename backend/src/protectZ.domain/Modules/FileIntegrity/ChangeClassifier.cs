using System.Text.RegularExpressions;

namespace protectZ.domain.Modules.FileIntegrity;

/// <summary>What identifies the state of a file. The size follows from the hash.</summary>
public sealed record FileState(byte[] Sha256, string? Mode, string? Owner)
{
    public bool Same(FileState? other) =>
        other is not null && Sha256.AsSpan().SequenceEqual(other.Sha256) && Mode == other.Mode && Owner == other.Owner;
}

/// <summary>Decides what a change means (spec 005). It only looks at what it is given, so the same input always gives the same result.</summary>
public static partial class ChangeClassifier
{
    public const string AsExpected = "as_expected";
    public const string NoBaseline = "no_baseline";
    public const string NotExpected = "not_expected";
    public const string ExpectedMissing = "expected_file_missing";
    public const string NewExecutable = "new_executable";
    public const string BecameExecutable = "became_executable";
    public const string HiddenScript = "hidden_script";

    private static readonly HashSet<string> Executable = new(StringComparer.OrdinalIgnoreCase)
    {
        "php", "php3", "php4", "php5", "php7", "php8", "phtml", "phar", "jsp", "jspx", "jspf", "war", "asp", "aspx", "ashx", "asmx", "asax", "cfm",
        "cgi", "pl", "py", "rb", "sh", "bash", "ps1", "psm1", "bat", "cmd", "vbs", "wsf", "exe", "dll", "so", "elf", "com", "scr", "msi", "jar",
    };

    /// <param name="hasBaseline">The directory has an approved baseline.</param>
    /// <param name="expected">The approved state of this file, or null if it should not exist.</param>
    /// <param name="before">State before the change, or null if it is new.</param>
    /// <param name="after">State after the change, or null if it was deleted.</param>
    /// <param name="path">Relative path with "/".</param>
    public static (ChangeClassification Classification, string Reason) Classify(
        bool hasBaseline, FileState? expected, FileState? before, FileState? after, string path)
    {
        if (hasBaseline && (after is null ? expected is null : after.Same(expected))) return (ChangeClassification.Approved, AsExpected);
        if (after is not null && Rule(before, after, path) is { } rule) return (ChangeClassification.Suspicious, rule);
        return (ChangeClassification.Unexpected, !hasBaseline ? NoBaseline : after is null ? ExpectedMissing : NotExpected);
    }

    private static string? Rule(FileState? before, FileState after, string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var parts = name.TrimEnd(' ', '.').Split('.');
        var executable = parts.Length > 1 && Executable.Contains(parts[^1]);
        // A changed script is an ordinary change; the hash alone never makes it suspicious.
        if (before is null && executable) return HarmlessLook().IsMatch(name) ? HiddenScript : NewExecutable;
        return (Rights(after.Mode) & ~Rights(before?.Mode) & RunOrSetId) != 0 && (before is not null || (Rights(after.Mode) & SetId) != 0)
            ? BecameExecutable : null;
    }

    private const int SetId = 0b110_000_000_000; // 6000: set user or group ID.
    private const int RunOrSetId = SetId | 0b001_001_001; // 0111

    /// <summary>Unix mode such as 0755. Windows has none.</summary>
    private static int Rights(string? mode)
    {
        if (string.IsNullOrEmpty(mode) || mode.Length > 5 || !mode.All(c => c is >= '0' and <= '7')) return 0;
        return Convert.ToInt32(mode, 8);
    }

    [GeneratedRegex(@"\.(jpe?g|png|gif|svg|webp|ico|bmp|pdf|txt|csv|docx?|xlsx?|zip|css|html?|json|xml|log|mp[34])\.[^.]+$", RegexOptions.IgnoreCase)]
    private static partial Regex HarmlessLook();
}
