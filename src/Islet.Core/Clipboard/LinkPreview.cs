using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Islet.Core.Clipboard;

/// <summary>What a copied link's page says about itself (Open Graph, else its title).</summary>
public sealed record LinkPreview(string? Title, string? Site, string? Description, Uri? Image)
{
    public bool IsEmpty => Title is null && Description is null && Image is null;
}

/// <summary>
/// TLS-26: reading a page's preview and deciding what may be fetched at all. Only http and https,
/// and never an address on this PC or the local network: a link on the clipboard must not become
/// a way to poke at the router or a local service.
/// </summary>
public static partial class LinkPreviews
{
    public const int MaxBytes = 1024 * 1024;

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    /// <summary>The link's scheme and host are fetchable (the resolved address is checked again on connect).</summary>
    public static bool MayFetch(Uri? link)
    {
        if (link is null || !link.IsAbsoluteUri || (link.Scheme != Uri.UriSchemeHttp && link.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        var host = link.IdnHost.TrimEnd('.');
        if (host.Length == 0 || host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) || !host.Contains('.', StringComparison.Ordinal) && !host.Contains(':', StringComparison.Ordinal))
        {
            return false;
        }

        return !IPAddress.TryParse(link.Host.Trim('[', ']'), out var address) || IsPublic(address);
    }

    /// <summary>False for loopback, private, link-local, CGNAT, multicast and unspecified addresses (v4 and v6).</summary>
    public static bool IsPublic(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.Broadcast))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 10
                || b[0] == 0
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19))
                || b[0] >= 224);
        }

        var bytes = address.GetAddressBytes();
        return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast
            || (bytes[0] & 0xFE) == 0xFC); // fc00::/7 unique local
    }

    /// <summary>Reads Open Graph (or Twitter) tags, falling back to &lt;title&gt;; relative image links are made absolute.</summary>
    public static LinkPreview Parse(string html, Uri page)
    {
        ArgumentNullException.ThrowIfNull(page);
        html ??= string.Empty;
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match tag in MetaTag().Matches(html))
        {
            var attributes = Attributes(tag.Value);
            var key = attributes.GetValueOrDefault("property") ?? attributes.GetValueOrDefault("name");
            if (key is not null && attributes.GetValueOrDefault("content") is { } content && !meta.ContainsKey(key))
            {
                meta[key] = content;
            }
        }

        var title = Clean(meta.GetValueOrDefault("og:title") ?? meta.GetValueOrDefault("twitter:title") ?? (TitleTag().Match(html) is { Success: true } t ? t.Groups[1].Value : null), 200);
        var site = Clean(meta.GetValueOrDefault("og:site_name"), 80) ?? page.Host.Replace("www.", string.Empty, StringComparison.OrdinalIgnoreCase);
        var description = Clean(meta.GetValueOrDefault("og:description") ?? meta.GetValueOrDefault("description") ?? meta.GetValueOrDefault("twitter:description"), 300);
        var imageText = meta.GetValueOrDefault("og:image") ?? meta.GetValueOrDefault("og:image:url") ?? meta.GetValueOrDefault("twitter:image");
        Uri? image = null;
        if (imageText is not null && Uri.TryCreate(page, WebUtility.HtmlDecode(imageText.Trim()), out var resolved) && MayFetch(resolved))
        {
            image = resolved;
        }

        return new LinkPreview(title, site, description, image);
    }

    private static Dictionary<string, string> Attributes(string tag)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match a in Attribute().Matches(tag))
        {
            values[a.Groups["name"].Value] = a.Groups["dq"].Success ? a.Groups["dq"].Value : a.Groups["sq"].Success ? a.Groups["sq"].Value : a.Groups["bare"].Value;
        }

        return values;
    }

    private static string? Clean(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var plain = Whitespace().Replace(WebUtility.HtmlDecode(text), " ").Trim();
        return plain.Length == 0 ? null : plain.Length <= max ? plain : plain[..(max - 1)].TrimEnd() + "…";
    }

    [GeneratedRegex(@"<meta\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaTag();

    [GeneratedRegex(@"(?<name>[a-zA-Z:_-]+)\s*=\s*(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)'|(?<bare>[^\s>]+))")]
    private static partial Regex Attribute();

    [GeneratedRegex(@"<title[^>]*>([\s\S]*?)</title>", RegexOptions.IgnoreCase)]
    private static partial Regex TitleTag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
