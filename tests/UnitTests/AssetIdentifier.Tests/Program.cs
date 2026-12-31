using protectZ.domain.Common.Exceptions;
using protectZ.domain.Modules.Assets;

// TC-ASSET-004: the same thing written differently gives one identifier.
void Same(AssetType type, string expected, params string[] texts)
{
    foreach (var text in texts.Append(expected))
    {
        string actual;
        try { actual = AssetIdentifier.Canonicalize(type, text); }
        catch (ValidationException e) { actual = $"rejected: {e.Errors["identifier"][0]}"; }
        Check.That(actual == expected, $"{type} {text}: expected {expected}, got {actual}");
    }
}
void Rejects(AssetType type, params string[] texts)
{
    foreach (var text in texts)
    {
        try { Check.That(false, $"{type} accepts {text} as {AssetIdentifier.Canonicalize(type, text)}"); }
        catch (ValidationException) { Check.That(true, ""); }
    }
}

Same(AssetType.Domain, "example.com", "EXAMPLE.com", " example.com ", "example.com.", "ｅxample.com", "example。com");
Same(AssetType.Domain, "xn--bcher-kva.example", "Bücher.example", "bu\u0308cher.example", "XN--BCHER-KVA.example");
Same(AssetType.Domain, "xn--pple-43d.com", "\u0430pple.com"); // Cyrillic look-alike stays different from apple.com.
Same(AssetType.Domain, "example.co.uk");
Rejects(AssetType.Domain, "", "  ", "example", "a_b.com", "-a.com", "a..com", ".com", "https://example.com", "example.com/x", "example.com:80",
    "1.2.3.4", "exa mple.com", "ex\u200dample.com", "ex\u00adample.com", "a\0.com", "xn--a.com", "*.example.com", new string('a', 64) + ".com",
    string.Join('.', Enumerable.Repeat("aaaaaaaaaa", 25)));
Same(AssetType.Subdomain, "shop.example.com", "Shop.Example.com.");
Rejects(AssetType.Subdomain, "example.com");

Same(AssetType.IpAddress, "192.0.2.1", " 192.0.2.1 ", "::ffff:192.0.2.1");
Same(AssetType.IpAddress, "2001:db8::1", "2001:DB8:0:0:0:0:0:1", "2001:0db8::0001");
Rejects(AssetType.IpAddress, "192.0.2", "192.0.2.01", "0x7f.1", "2130706433", "192.0.2.0/24", "fe80::1%eth0", "[::1]", "192.0.2.256", "example.com", "192.0.2.1:80");

foreach (var type in new[] { AssetType.Website, AssetType.WebApplication, AssetType.Api })
{
    Same(type, "https://example.com", "HTTPS://Example.com:443/", "https://example.com./", "https://example.com");
    Same(type, "http://example.com:8080/Shop/~a", "http://example.com:8080/x/../Shop/%7ea/");
    Same(type, "https://xn--bcher-kva.example/%C3%A9", "https://bücher.example/é", "https://bücher.example/%c3%a9", "https://bücher.example/e\u0301");
}
Same(AssetType.Website, "http://intranet", "http://INTRANET/");
Same(AssetType.Website, "https://127.0.0.1", "https://2130706433", "https://[::ffff:127.0.0.1]");
Same(AssetType.Website, "https://[2001:db8::1]:8443", "https://[2001:DB8:0::1]:8443/");
Rejects(AssetType.Website, "example.com", "ftp://example.com", "javascript:alert(1)", "file:///etc/passwd", "//example.com", "https://user:secret@example.com",
    "https://user@example.com", "https://example.com/?q=1", "https://example.com?", "https://example.com/#a", "https://a_b.com", "https://", "https://exa mple.com");

Same(AssetType.Repository, "github.com/acme/shop", "https://github.com/Acme/Shop.git", "git@github.com:acme/shop.git", "ssh://git@github.com/acme/shop",
    "http://github.com/acme/shop/", "GitHub.com/acme/shop");
Same(AssetType.Repository, "gitlab.example.com/group/sub/shop", "git@gitlab.example.com:group/sub/shop.git");
Rejects(AssetType.Repository, "acme/shop", "github.com", "github.com/acme", "https://token@github.com/acme/shop", "https://user:token@github.com/acme/shop",
    "https://github.com/acme/shop?tab=x", "github.com//acme/shop", "C:/repos/shop");

Same(AssetType.Server, "web-01", "WEB-01", "web-01.");
Same(AssetType.Server, "192.0.2.1", "192.0.2.1");
Same(AssetType.Server, "web-01.example.com");
Rejects(AssetType.Server, "web 01", "web/01", "192.0.2.300");

foreach (var type in new[] { AssetType.CloudResource, AssetType.Container, AssetType.Database, AssetType.DeploymentEnvironment, AssetType.MonitoredDirectory })
{
    Same(type, "web-01:/var/Www", "  web-01:/var/Www ");
    Rejects(type, "", " ", "a\nb", "a\u202eb", "a\u200bb", "a\ud800b", new string('x', 501));
}
Rejects(AssetType.Website, "https://example.com/" + new string('é', 400)); // Too long only after encoding.

Check.That(Enum.GetValues<AssetType>().Length == 13, "all types of spec 002");

Check.That(AssetIdentifier.NormalizeTag("  Prod ") == "prod" && AssetIdentifier.NormalizeTag("E\u0301T") == "ét", "tags ignore case and form");
foreach (var bad in new[] { "", " ", "a\nb", "a\u200bb", new string('x', 51) })
{
    try { AssetIdentifier.NormalizeTag(bad); Check.That(false, $"tag {bad}"); }
    catch (ValidationException e) { Check.That(e.Errors.ContainsKey("tags"), "tag error names the field"); }
}
return Check.Summary("Asset identifiers");
