using System.Text;
using System.Net;
using Octokit;
using Polly;
using Polly.Retry;
using EnterpriseKnowledgePlatform.Contracts;
using EnterpriseKnowledgePlatform.Domain;

namespace EnterpriseKnowledgePlatform.Connectors.GitHub;

public class GitHubConnector : IConnector
{
    private readonly GitHubClient _client;
    private readonly AsyncRetryPolicy _retryPolicy;

    public GitHubConnector(string? token = null)
    {
        _client = new GitHubClient(new ProductHeaderValue("EnterpriseKnowledgePlatform"));
        // Set timeout via HttpClient
        if (!string.IsNullOrWhiteSpace(token))
        {
            _client.Credentials = new Credentials(token);
        }

        // Retry policy for transient failures and rate limiting
        _retryPolicy = Policy
            .Handle<HttpRequestException>()
            .Or<TaskCanceledException>()
            .Or<ApiException>(ex => ex.StatusCode == HttpStatusCode.Forbidden && ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
            .WaitAndRetryAsync(
                retryCount: 3,
                sleepDurationProvider: attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)),
                onRetry: (ex, delay, attempt, ctx) =>
                {
                    // Log retry attempt (in production, use ILogger)
                    Console.WriteLine($"[GitHubConnector] Retry attempt {attempt} after {delay.TotalSeconds}s due to: {ex.Message}");
                });
    }

    public bool CanHandle(string sourceType) => sourceType == "github";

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
        return Task.FromResult(TryParseGitHubSource(source, out _, out _, out _));
    }

    public async Task<ExtractedDocument> ExtractDocumentAsync(string source, CancellationToken ct = default)
    {
        if (!TryParseGitHubSource(source, out var owner, out var repo, out var path))
            throw new ArgumentException("Invalid GitHub source format. Use 'owner/repo/path' or GitHub URL.");

        var sections = new List<ExtractedSection>();
        var sb = new StringBuilder();
        var order = 0;
        string title = $"{owner}/{repo}";
        string language = "en";

        try
        {
            var contents = await _retryPolicy.ExecuteAsync(ct => _client.Repository.Content.GetAllContents(owner, repo, path), ct);

            foreach (var content in contents)
            {
                ct.ThrowIfCancellationRequested();

                if (content.Type == ContentType.File && IsTextFile(content.Name))
                {
                    var fileContent = await GetFileContent(content);
                    if (!string.IsNullOrWhiteSpace(fileContent))
                    {
                        order++;
                        var heading = content.Path;
                        sections.Add(new ExtractedSection(Heading: heading, Content: fileContent, Order: order));
                        sb.AppendLine(fileContent);
                    }
                }
                else if (content.Type == ContentType.Dir)
                {
                    var subSections = await ExtractDirectoryRecursive(owner, repo, content.Path, ct);
                    sections.AddRange(subSections.sections);
                    sb.Append(subSections.content);
                    order = subSections.lastOrder;
                }
            }
        }
        catch (NotFoundException)
        {
            throw new ArgumentException($"Repository or path not found: {owner}/{repo}/{path}");
        }
        catch (AuthorizationException)
        {
            throw new UnauthorizedAccessException("GitHub API access denied. Check token permissions.");
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.Forbidden && ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("GitHub API rate limit exceeded. Please wait before retrying.");
        }

        if (sections.Count == 0)
        {
            sections.Add(new ExtractedSection(Heading: "Content", Content: "No text files found in the specified path.", Order: 1));
            sb.AppendLine("No text files found in the specified path.");
        }

        var metadata = new Metadata
        {
            Author = owner,
            Tags = $"github,{repo}",
            Keywords = path
        };

        return new ExtractedDocument(
            Title: title,
            Summary: CreateSummary(sb.ToString()),
            Content: sb.ToString(),
            Language: language,
            Metadata: metadata,
            Sections: sections);
    }

    private async Task<(IReadOnlyList<ExtractedSection> sections, string content, int lastOrder)> ExtractDirectoryRecursive(
        string owner, string repo, string path, CancellationToken ct, int startOrder = 0)
    {
        var sections = new List<ExtractedSection>();
        var sb = new StringBuilder();
        var order = startOrder;

        var contents = await _retryPolicy.ExecuteAsync(ct => _client.Repository.Content.GetAllContents(owner, repo, path), ct);

        foreach (var content in contents)
        {
            ct.ThrowIfCancellationRequested();

            if (content.Type == ContentType.File && IsTextFile(content.Name))
            {
                var fileContent = await GetFileContent(content);
                if (!string.IsNullOrWhiteSpace(fileContent))
                {
                    order++;
                    sections.Add(new ExtractedSection(Heading: content.Path, Content: fileContent, Order: order));
                    sb.AppendLine(fileContent);
                }
            }
            else if (content.Type == ContentType.Dir)
            {
                var subResult = await ExtractDirectoryRecursive(owner, repo, content.Path, ct, order);
                sections.AddRange(subResult.sections);
                sb.Append(subResult.content);
                order = subResult.lastOrder;
            }
        }

        return (sections, sb.ToString(), order);
    }

    private static bool IsTextFile(string fileName)
    {
        var textExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".md", ".markdown", ".txt", ".cs", ".js", ".ts", ".py", ".java", ".go", ".rs",
            ".json", ".yaml", ".yml", ".xml", ".html", ".css", ".scss", ".sql", ".sh",
            ".bat", ".ps1", ".dockerfile", ".gitignore", ".gitattributes", ".editorconfig",
            ".csproj", ".fsproj", ".vbproj", ".sln", ".props", ".targets", ".config",
            ".ini", ".toml", ".cfg", ".conf", ".log", ".csv", ".tsv"
        };

        var ext = Path.GetExtension(fileName);
        return textExtensions.Contains(ext);
    }

    private static async Task<string> GetFileContent(RepositoryContent content)
    {
        if (string.Equals(content.Encoding, "base64", StringComparison.OrdinalIgnoreCase) && content.Content != null)
        {
            var bytes = Convert.FromBase64String(content.Content.Replace("\n", "").Replace(" ", ""));
            return Encoding.UTF8.GetString(bytes);
        }
        return string.Empty;
    }

    private static bool TryParseGitHubSource(string source, out string owner, out string repo, out string path)
    {
        owner = repo = path = string.Empty;

        if (string.IsNullOrWhiteSpace(source))
            return false;

        source = source.Trim();

        if (source.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(source);
            var segments = uri.AbsolutePath.Trim('/').Split('/');
            if (segments.Length >= 2)
            {
                owner = segments[0];
                repo = segments[1];
                path = segments.Length > 4 && segments[2] == "tree" ? string.Join("/", segments[4..]) : string.Empty;
                return true;
            }
        }
        else
        {
            var parts = source.Split('/', 3);
            if (parts.Length >= 2)
            {
                owner = parts[0];
                repo = parts[1];
                path = parts.Length > 2 ? parts[2] : string.Empty;
                return true;
            }
        }

        return false;
    }

    private static string CreateSummary(string content)
    {
        var normalized = content.Replace("\n", " ").Trim();
        return normalized.Length <= 200 ? normalized : normalized[..200].TrimEnd() + "...";
    }
}