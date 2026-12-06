using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using EnterpriseKnowledgePlatform.Contracts;
using EnterpriseKnowledgePlatform.Domain;

namespace EnterpriseKnowledgePlatform.Connectors.Website;

public class WebsiteConnector : IConnector
{
    private static readonly IBrowsingContext Context = BrowsingContext.New(Configuration.Default);
    private static readonly HttpClient HttpClient = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate })
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = 10 * 1024 * 1024 // 10 MB max response
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("EnterpriseKnowledgePlatform/1.0 (+local-ingestion)");
        return client;
    }

    public bool CanHandle(string sourceType) => sourceType == "website";

    public async Task<string> Extract(string url)
    {
        var doc = await ExtractDocumentAsync(url);
        return doc.Content;
    }

    public Task<Metadata?> GetMetadata(string url)
    {
        var metadata = new Metadata
        {
            Author = string.Empty,
            CreatedDate = null,
            ModifiedDate = null,
            Keywords = string.Empty,
            Tags = string.Empty
        };
        return Task.FromResult<Metadata?>(metadata);
    }

    public Task<string> GetContent(string url)
    {
        return Extract(url);
    }

    public Task<bool> Validate(string url)
    {
        return IsSafeUrlAsync(url);
    }

    public async Task<ExtractedDocument> ExtractDocumentAsync(string url, CancellationToken ct = default)
    {
        if (!await IsSafeUrlAsync(url))
            throw new ArgumentException("URL is not allowed.");

        var html = await DownloadHtmlAsync(url, ct);
        var document = await Context.OpenAsync(req => req.Content(html));
        var title = StripWhitespace(document.Title) ?? url;

        var (sections, bodyText) = ParseSections(document);
        var content = string.Join("\n\n", sections.Select(s => s.Content));
        var language = document.QuerySelector("html")?.GetAttribute("lang") ?? "en";

        var metadata = new Metadata
        {
            Author = GetMetaContent(document, "author"),
            ModifiedDate = TryParseDate(GetMetaContent(document, "modified") ?? GetMetaContent(document, "article:modified_time")),
            Keywords = GetMetaContent(document, "keywords"),
            Tags = string.Empty
        };

        var summary = CreateSummary(content);

        return new ExtractedDocument(
            Title: title,
            Summary: summary,
            Content: content,
            Language: language,
            Metadata: metadata,
            Sections: sections);
    }

    internal static async Task<bool> IsSafeUrlAsync(string url, Func<string, Task<IPAddress[]>>? resolve = null)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return false;

        if (uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
            return false;

        if (IPAddress.TryParse(uri.Host, out var literal))
            return !IsBlockedAddress(literal);

        resolve ??= Dns.GetHostAddressesAsync;
        IPAddress[] addresses;
        try
        {
            addresses = await resolve(uri.DnsSafeHost);
        }
        catch (SocketException)
        {
            return false;
        }

        return addresses.Length > 0 && addresses.All(a => !IsBlockedAddress(a));
    }

    private static async Task<string> DownloadHtmlAsync(string url, CancellationToken ct)
    {
        using var response = await HttpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (contentType is not null && !contentType.Contains("html", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Unsupported content type '{contentType}' for URL '{url}'.");

        var raw = await response.Content.ReadAsByteArrayAsync(ct);
        var charset = response.Content.Headers.ContentType?.CharSet;
        var encoding = DetectEncoding(raw, charset) ?? Encoding.UTF8;
        return encoding.GetString(raw);
    }

    private static Encoding? DetectEncoding(byte[] raw, string? charset)
    {
        if (!string.IsNullOrEmpty(charset) && Encoding.GetEncoding(charset) is { } ce) return ce;
        return raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF
            ? Encoding.UTF8 : null;
    }

    private static (IReadOnlyList<ExtractedSection> sections, string bodyText) ParseSections(IDocument document)
    {
        var main = document.QuerySelector("main")
            ?? document.QuerySelector("article")
            ?? document.QuerySelector("[role=main]")
            ?? document.QuerySelector("body")
            ?? document.DocumentElement!;

        var sections = new List<ExtractedSection>();
        var order = 0;
        var sb = new StringBuilder();

        foreach (var child in main.Children)
        {
            var tagName = child.TagName.ToUpperInvariant();
            var level = 0;
            if (tagName.StartsWith("H", StringComparison.Ordinal) && tagName.Length >= 2 && char.IsDigit(tagName[1]))
                int.TryParse(tagName.AsSpan()[1..], out level);

            if (level is >= 1 and <= 3)
            {
                var heading = StripWhitespace(child.TextContent);
                if (string.IsNullOrEmpty(heading)) continue;

                var content = CollectParagraphText(child);
                if (string.IsNullOrEmpty(content)) continue;

                order++;
                sections.Add(new ExtractedSection(Heading: heading, Content: content, Order: order));
                sb.AppendLine(content);
            }
        }

        if (sections.Count == 0)
        {
            var text = StripWhitespace(main.TextContent);
            if (!string.IsNullOrEmpty(text))
            {
                sections.Add(new ExtractedSection(Heading: document.Title ?? "Content", Content: text, Order: 1));
                sb.AppendLine(text);
            }
        }

        return (sections, sb.ToString());
    }

    private static string CollectParagraphText(IElement element)
    {
        var sb = new StringBuilder();
        var paragraphs = element.QuerySelectorAll("p");
        foreach (var p in paragraphs)
        {
            var text = StripWhitespace(p.TextContent);
            if (!string.IsNullOrEmpty(text))
                sb.AppendLine(text);
        }

        if (sb.Length == 0)
        {
            var text = StripWhitespace(element.TextContent);
            if (!string.IsNullOrEmpty(text))
                sb.AppendLine(text);
        }

        return sb.ToString().Trim();
    }

    private static string GetMetaContent(IDocument document, string selector)
    {
        var el = document.QuerySelector($"meta[name='{selector}'], meta[property='{selector}']");
        return StripWhitespace(el?.GetAttribute("content") ?? string.Empty);
    }

    private static DateTime? TryParseDate(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        return DateTime.TryParse(value, null, System.Globalization.DateTimeStyles.AssumeUniversal, out var dt)
            ? dt
            : (DateTime?)null;
    }

    private static string CreateSummary(string content)
    {
        var normalized = StripWhitespace(content).Replace("\n", " ");
        return normalized.Length <= 200 ? normalized : normalized[..200].TrimEnd() + "...";
    }

    private static string? StripWhitespace(string? value)
    {
        if (value is null) return null;
        return string.Join(" ", value.Split(default(char[]), StringSplitOptions.RemoveEmptyEntries));
    }

    private static bool IsBlockedAddress(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
            return true;

        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            if (bytes[0] == 0) return true; // 0.0.0.0/8
            if (bytes[0] == 10) return true; // 10.0.0.0/8
            if (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) return true; // 100.64.0.0/10
            if (bytes[0] == 127) return true; // 127.0.0.0/8
            if (bytes[0] == 169 && bytes[1] == 254) return true; // 169.254.0.0/16 (link-local/metadata)
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true; // 172.16.0.0/12
            if (bytes[0] == 192 && bytes[1] == 168) return true; // 192.168.0.0/16
            if (bytes[0] >= 224) return true; // multicast/reserved
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.IPv6Loopback)) return true;
            if (bytes[0] == 0xfc || bytes[0] == 0xfd) return true; // fc00::/7 unique local
            if (bytes[0] == 0xfe && (bytes[1] & 0xc0) == 0x80) return true; // fe80::/10 link-local
            if (bytes[0] == 0xff) return true; // multicast
            return false;
        }

        return true;
    }
}
