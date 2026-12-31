using System.Security.Cryptography;
using System.Text;

namespace protectZ.agent;

/// <summary>
/// Files that only the agent may read. On Linux the rights of the file protect them; on Windows their content is also
/// encrypted with a key of the computer, so a copied file is useless elsewhere.
/// </summary>
internal static class SecretFiles
{
    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("protectZ.agent.v1");

    public static void CreateDirectory(string path)
    {
        // On Windows the installer sets the rights of the folder.
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Written beside the old one and then exchanged, so that a crash leaves one of them whole.</summary>
    public static void Write(string path, byte[] content)
    {
        var data = OperatingSystem.IsWindows() ? ProtectedData.Protect(content, Purpose, DataProtectionScope.LocalMachine) : content;
        var temporary = path + ".new";
        File.Delete(temporary);
        using (var file = Create(temporary, FileMode.CreateNew))
        {
            file.Write(data);
            file.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
    }

    public static byte[]? Read(string path)
    {
        if (!File.Exists(path)) return null;
        var data = File.ReadAllBytes(path);
        return OperatingSystem.IsWindows() ? ProtectedData.Unprotect(data, Purpose, DataProtectionScope.LocalMachine) : data;
    }

    public static FileStream Create(string path, FileMode mode)
    {
        var options = new FileStreamOptions { Mode = mode, Access = FileAccess.ReadWrite, Share = FileShare.Read };
        if (!OperatingSystem.IsWindows() && mode != FileMode.Open) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }
}
