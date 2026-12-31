using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace protectZ.agent;

/// <summary>What is recorded about a file. Never its content.</summary>
public sealed record FileFacts(string Sha256, long Size, string? Mode, string? Owner)
{
    private const int Attempts = 3;

    /// <summary>
    /// Reads a file until it did not change while it was read. A file that is written all the time gets the last result.
    /// Null if it is gone.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">The agent's account may not read it.</exception>
    /// <exception cref="IOException">It cannot be read now, for example because it is locked.</exception>
    public static async Task<FileFacts?> ReadAsync(string path, CancellationToken ct)
    {
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                var info = new FileInfo(path);
                if (!info.Exists && info.LinkTarget is null) return null;
                var (mode, owner) = OperatingSystem.IsWindows() ? WindowsRights(info) : UnixRights(path);
                // A link is recorded with where it points, and not followed: it could lead out of the folder.
                if (info.LinkTarget is { } target)
                    return new(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"link:{target}"))), 0, mode, owner);

                var before = (info.Length, info.LastWriteTimeUtc);
                string hash;
                await using (var file = new FileStream(path, new FileStreamOptions
                {
                    Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                    BufferSize = 0,
                }))
                    hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct));
                info.Refresh();
                if (!info.Exists) return null;
                if (before == (info.Length, info.LastWriteTimeUtc) || attempt == Attempts) return new(hash, info.Length, mode, owner);
                await Task.Delay(500, ct);
            }
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    [SupportedOSPlatform("windows")]
    private static (string? Mode, string? Owner) WindowsRights(FileInfo info)
    {
        var security = info.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        // Windows has no short form of the rights. A part of their hash shows that they changed.
        var rights = security.GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        return ($"acl-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rights)))[..12]}", security.GetOwner(typeof(SecurityIdentifier))?.Value);
    }

    [UnsupportedOSPlatform("windows")]
    private static unsafe (string? Mode, string? Owner) UnixRights(string path)
    {
        // statx has the same layout on every processor, unlike stat.
        var buffer = stackalloc byte[256];
        if (Statx(-100, path, 0x100 /* not following a link */, 0x1f, buffer) != 0) return (null, null);
        var (user, group, mode) = (*(uint*)(buffer + 20), *(uint*)(buffer + 24), *(ushort*)(buffer + 28) & 0xFFF);
        return (Convert.ToString(mode, 8).PadLeft(4, '0'), string.Create(CultureInfo.InvariantCulture, $"{user}:{group}"));
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern unsafe int Statx(int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, byte* buffer);
}
