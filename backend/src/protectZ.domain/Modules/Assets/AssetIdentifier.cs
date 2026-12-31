using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using protectZ.domain.Common.Exceptions;

namespace protectZ.domain.Modules.Assets;

/// <summary>
/// Brings an identifier into one canonical form, so that the same thing written differently is found as a duplicate
/// (spec 002). It only looks at the text and never connects to anything.
/// </summary>
public static partial class AssetIdentifier
{
    /// <summary>Also keeps the value small enough for a database index.</summary>
    public const int MaxLength = 500;
    public const int MaxTagLength = 50;

    /// <exception cref="ValidationException">Not a valid identifier for this type.</exception>
    public static string Canonicalize(AssetType type, string text)
    {
        text = Clean(text) ?? throw Invalid("Invisible or invalid characters are not allowed.");
        if (text.Length == 0) throw Invalid("Enter an identifier.");
        var key = type switch
        {
            AssetType.Domain => HostName(text, 2) ?? throw Invalid("Enter a domain such as example.com."),
            AssetType.Subdomain => HostName(text, 3) ?? throw Invalid("Enter a subdomain such as shop.example.com."),
            AssetType.IpAddress => Ip(text) ?? throw Invalid("Enter one IPv4 or IPv6 address."),
            AssetType.Website or AssetType.WebApplication or AssetType.Api => WebAddress(text),
            AssetType.Repository => Repository(text),
            AssetType.Server => Ip(text) ?? HostName(text, 1) ?? throw Invalid("Enter a host name or an IP address."),
            // No common format. Case can matter, so it is kept.
            _ => text,
        };
        return key.Length <= MaxLength ? key : throw Invalid($"Use at most {MaxLength} characters.");
    }

    /// <summary>Tags that differ only in case or outer spaces are the same tag.</summary>
    /// <param name="text">Can be null, because a JSON list may contain null.</param>
    public static string NormalizeTag(string? text)
    {
        var tag = Clean(text ?? "")?.ToLowerInvariant();
        return tag is { Length: > 0 and <= MaxTagLength }
            ? tag
            : throw new ValidationException("tags", $"A tag needs 1 to {MaxTagLength} visible characters.");
    }

    /// <summary>Null if the text holds characters that nobody can see, which would hide a duplicate.</summary>
    private static string? Clean(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune == Rune.ReplacementChar || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                return null;
        }
        return text.Trim().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Lower-case punycode without the final dot. A look-alike from another alphabet stays visible as xn--…</summary>
    private static string? HostName(string text, int minLabels)
    {
        string ascii;
        try
        {
            ascii = Idn.GetAscii(text).ToLowerInvariant().TrimEnd('.');
            // Text that already is punycode must be the form that the readable name gives.
            if (Idn.GetAscii(Idn.GetUnicode(ascii)) != ascii) return null;
        }
        catch (ArgumentException) { return null; }
        var labels = ascii.Split('.');
        // A numeric last label means that it was meant as an IP address.
        return labels.Length >= minLabels && ascii.Length <= 253 && !labels[^1].All(char.IsAsciiDigit) ? ascii : null;
    }

    /// <summary>Strict: .NET also accepts forms such as 0x7f.1 or 010.0.0.1, which programs read differently.</summary>
    private static string? Ip(string text)
    {
        if (text.Contains('%') || text.Contains('[') || !IPAddress.TryParse(text, out var ip)) return null;
        if (ip.AddressFamily == AddressFamily.InterNetwork) return ip.ToString() == text ? text : null;
        return (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
    }

    private static string WebAddress(string text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw Invalid("Enter an address such as https://example.com/shop.");
        if (uri.UserInfo.Length > 0) throw Invalid("Remove the user name or password from the address.");
        if (text.Contains('?') || text.Contains('#')) throw Invalid("Remove the part after ? or #.");
        var host = Host(uri) ?? throw Invalid("The host name is not valid.");
        return $"{uri.Scheme}://{host}{(uri.IsDefaultPort ? "" : $":{uri.Port}")}{Path(uri)}";
    }

    /// <summary>
    /// host/owner/name, from a web, ssh or scp-style address. Lower case, because the large providers ignore case.
    /// </summary>
    private static string Repository(string text)
    {
        const string Example = "Enter a repository such as https://github.com/owner/name.";
        if (ScpAddress().Match(text) is { Success: true } scp) text = $"ssh://{scp.Groups[1].Value}/{scp.Groups[2].Value}";
        else if (!text.Contains("://")) text = $"https://{text}";

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http" or "ssh")) throw Invalid(Example);
        if (uri.UserInfo.Length > 0 && !(uri.Scheme == "ssh" && uri.UserInfo == "git"))
            throw Invalid("Remove the user name, password or token from the address.");
        if (text.Contains('?') || text.Contains('#')) throw Invalid("Remove the part after ? or #.");
        var host = HostName(uri.IdnHost, 2) ?? throw Invalid(Example);
        var path = Path(uri).ToLowerInvariant();
        if (path.EndsWith(".git", StringComparison.Ordinal)) path = path[..^4];
        if (!RepositoryPath().IsMatch(path)) throw Invalid(Example);
        return host + path;
    }

    private static string? Host(Uri uri) => uri.HostNameType switch
    {
        UriHostNameType.IPv4 => uri.IdnHost,
        UriHostNameType.IPv6 => Ip(uri.IdnHost) is { } ip ? ip.Contains(':') ? $"[{ip}]" : ip : null,
        UriHostNameType.Dns => HostName(uri.IdnHost, 1),
        _ => null,
    };

    /// <summary>Dot segments and needless escapes are already resolved by Uri.</summary>
    private static string Path(Uri uri) =>
        Escape().Replace(uri.AbsolutePath.TrimEnd('/'), m => m.Value.ToUpperInvariant());

    private static ValidationException Invalid(string message) => new("identifier", message);

    private static readonly IdnMapping Idn = new() { UseStd3AsciiRules = true };

    [GeneratedRegex("%[0-9a-fA-F]{2}")]
    private static partial Regex Escape();

    [GeneratedRegex(@"^(?:git@)?([^/:@\s]+):(?!/|\d+/)([^\s]+)$")]
    private static partial Regex ScpAddress();

    [GeneratedRegex(@"^(/[\w.~%-]+){2,}$")]
    private static partial Regex RepositoryPath();
}
