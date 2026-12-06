using System.Text;
using Markdig;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using EnterpriseKnowledgePlatform.Contracts;
using EnterpriseKnowledgePlatform.Domain;

namespace EnterpriseKnowledgePlatform.Connectors.Markdown;

public class MarkdownConnector : IConnector
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseYamlFrontMatter()
        .Build();

    public bool CanHandle(string sourceType) => sourceType == "markdown";

    public async Task<string> Extract(string source)
    {
        var doc = await ExtractDocumentAsync(source);
        return doc.Content;
    }

    public Task<Metadata?> GetMetadata(string source)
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

    public Task<string> GetContent(string source)
    {
        return Extract(source);
    }

    public Task<bool> Validate(string source)
    {
        return Task.FromResult(!string.IsNullOrWhiteSpace(source));
    }

    public async Task<ExtractedDocument> ExtractDocumentAsync(string source, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(source))
            throw new ArgumentException("Markdown content cannot be empty.");

        var document = Markdig.Markdown.Parse(source, Pipeline);
        var sections = new List<ExtractedSection>();
        var order = 0;
        var sb = new StringBuilder();

        var yamlBlock = document.Descendants<YamlFrontMatterBlock>().FirstOrDefault();
        string? yamlTitle = null;
        string? yamlLang = null;
        var metadata = new Metadata
        {
            Author = string.Empty,
            CreatedDate = null,
            ModifiedDate = null,
            Keywords = string.Empty,
            Tags = string.Empty
        };

        if (yamlBlock != null)
        {
            var yaml = yamlBlock.Lines.ToString();
            ParseYamlFrontMatter(yaml, metadata);
            yamlTitle = GetYamlValue(yamlBlock, "title");
            yamlLang = GetYamlValue(yamlBlock, "lang");
        }

        foreach (var block in document)
        {
            if (block is HeadingBlock headingBlock)
            {
                var headingText = GetPlainText(headingBlock.Inline);
                if (!string.IsNullOrWhiteSpace(headingText))
                {
                    var content = GetContentUntilNextHeading(document, block);
                    if (!string.IsNullOrWhiteSpace(content))
                    {
                        order++;
                        sections.Add(new ExtractedSection(Heading: headingText, Content: content, Order: order));
                        sb.AppendLine(content);
                    }
                }
            }
        }

        if (sections.Count == 0)
        {
            var allText = GetPlainText(document);
            if (!string.IsNullOrWhiteSpace(allText))
            {
                var docTitle = yamlTitle ?? "Content";
                sections.Add(new ExtractedSection(Heading: docTitle, Content: allText, Order: 1));
                sb.AppendLine(allText);
            }
        }

        var title = metadata.Author ?? yamlTitle ?? "Markdown Document";
        var language = yamlLang ?? "en";

        return new ExtractedDocument(
            Title: title,
            Summary: CreateSummary(sb.ToString()),
            Content: sb.ToString(),
            Language: language,
            Metadata: metadata,
            Sections: sections);
    }

    private static string GetPlainText(ContainerInline inline)
    {
        var sb = new StringBuilder();
        foreach (var child in inline)
        {
            if (child is LiteralInline lit)
                sb.Append(lit.Content.ToString());
            else if (child is LinkInline link)
                sb.Append(GetPlainText(link));
        }
        return sb.ToString();
    }

    private static string GetPlainText(MarkdownObject obj)
    {
        var sb = new StringBuilder();
        CollectText(obj, sb);
        return sb.ToString().Trim();
    }

    private static void CollectText(MarkdownObject obj, StringBuilder sb)
    {
        if (obj is LiteralInline lit)
            sb.Append(lit.Content.ToString());
        else if (obj is ContainerInline container)
        {
            foreach (var child in container)
                CollectText(child, sb);
        }
        else if (obj is LeafBlock leaf)
        {
            var text = leaf.Lines.ToString();
            if (!string.IsNullOrWhiteSpace(text))
                sb.AppendLine(text);
        }
        else if (obj is ContainerBlock containerBlock)
        {
            foreach (var child in containerBlock)
                CollectText(child, sb);
        }
    }

    private static string GetContentUntilNextHeading(MarkdownDocument document, Block currentHeading)
    {
        var sb = new StringBuilder();
        var foundCurrent = false;

        foreach (var block in document)
        {
            if (block == currentHeading)
            {
                foundCurrent = true;
                continue;
            }

            if (foundCurrent)
            {
                if (block is HeadingBlock)
                    break;

                var text = GetPlainText(block);
                if (!string.IsNullOrWhiteSpace(text))
                    sb.AppendLine(text);
            }
        }

        return sb.ToString().Trim();
    }

    private static void ParseYamlFrontMatter(string yaml, Metadata metadata)
    {
        var lines = yaml.Split('\n');
        foreach (var line in lines)
        {
            var idx = line.IndexOf(':');
            if (idx <= 0) continue;

            var key = line[..idx].Trim().ToLowerInvariant();
            var value = line[(idx + 1)..].Trim().Trim('"', '\'');

            switch (key)
            {
                case "author":
                    metadata = metadata with { Author = value };
                    break;
                case "date":
                case "created":
                    if (DateTime.TryParse(value, out var dt))
                        metadata = metadata with { CreatedDate = dt };
                    break;
                case "modified":
                case "updated":
                    if (DateTime.TryParse(value, out var mdt))
                        metadata = metadata with { ModifiedDate = mdt };
                    break;
                case "tags":
                case "keywords":
                    metadata = metadata with { Keywords = value, Tags = value };
                    break;
            }
        }
    }

    private static string? GetYamlValue(YamlFrontMatterBlock yamlBlock, string key)
    {
        var lines = yamlBlock.Lines.ToString().Split('\n');
        foreach (var line in lines)
        {
            var idx = line.IndexOf(':');
            if (idx <= 0) continue;
            var k = line[..idx].Trim().ToLowerInvariant();
            if (k == key.ToLowerInvariant())
                return line[(idx + 1)..].Trim().Trim('"', '\'');
        }
        return null;
    }

    private static string CreateSummary(string content)
    {
        var normalized = content.Replace("\n", " ").Trim();
        return normalized.Length <= 200 ? normalized : normalized[..200].TrimEnd() + "...";
    }
}