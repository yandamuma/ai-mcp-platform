using System.IO;
using System.Text;
using Docnet.Core;
using Docnet.Core.Models;
using Docnet.Core.Readers;
using EnterpriseKnowledgePlatform.Contracts;
using EnterpriseKnowledgePlatform.Domain;

namespace EnterpriseKnowledgePlatform.Connectors.Pdf;

public class PdfConnector : IConnector
{
    public bool CanHandle(string sourceType) => sourceType == "pdf";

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

    // Maximum PDF size: 50 MB
    private const long MaxPdfSizeBytes = 50 * 1024 * 1024;

    public async Task<ExtractedDocument> ExtractDocumentAsync(string source, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(source))
            throw new ArgumentException("PDF content (base64) cannot be empty.");

        byte[] pdfBytes;
        try
        {
            pdfBytes = Convert.FromBase64String(source);
        }
        catch (FormatException)
        {
            throw new ArgumentException("Invalid base64 PDF content.");
        }

        if (pdfBytes.Length > MaxPdfSizeBytes)
            throw new ArgumentException($"PDF size exceeds maximum allowed size of {MaxPdfSizeBytes / (1024 * 1024)} MB.");

        var sections = new List<ExtractedSection>();
        var sb = new StringBuilder();
        var order = 0;
        string title = "PDF Document";
        string language = "en";

        try
        {
            // Docnet expects a file path, so write to temp file
            var tempPath = Path.GetTempFileName();
            File.WriteAllBytes(tempPath, pdfBytes);
            try
            {
                using var docReader = DocLib.Instance.GetDocReader(tempPath, new PageDimensions(100, 100));
                var pageCount = docReader.GetPageCount();

                for (int pageNum = 0; pageNum < pageCount; pageNum++)
                {
                    ct.ThrowIfCancellationRequested();

                    using var page = docReader.GetPageReader(pageNum);
                    var pageText = page.GetText();
                    
                    if (!string.IsNullOrWhiteSpace(pageText))
                    {
                        order++;
                        var heading = $"Page {pageNum + 1}";
                        sections.Add(new ExtractedSection(Heading: heading, Content: pageText, Order: order));
                        sb.AppendLine(pageText);
                    }
                }
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }
        catch (Exception ex)
        {
            sections.Add(new ExtractedSection(
                Heading: "Extraction Error",
                Content: $"Failed to extract text: {ex.Message}",
                Order: 1));
            sb.AppendLine($"Failed to extract text: {ex.Message}");
        }

        if (sections.Count == 0)
        {
            sections.Add(new ExtractedSection(
                Heading: "Content",
                Content: "No extractable text found in PDF.",
                Order: 1));
            sb.AppendLine("No extractable text found in PDF.");
        }

        var metadata = new Metadata
        {
            Author = string.Empty,
            CreatedDate = null,
            ModifiedDate = null,
            Keywords = "pdf",
            Tags = "pdf"
        };

        return new ExtractedDocument(
            Title: title,
            Summary: CreateSummary(sb.ToString()),
            Content: sb.ToString(),
            Language: language,
            Metadata: metadata,
            Sections: sections);
    }

    private static string CreateSummary(string content)
    {
        var normalized = content.Replace("\n", " ").Trim();
        return normalized.Length <= 200 ? normalized : normalized[..200].TrimEnd() + "...";
    }
}