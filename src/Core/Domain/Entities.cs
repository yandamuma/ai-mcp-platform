namespace EnterpriseKnowledgePlatform.Domain;

public record Source
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public string Url { get; init; } = string.Empty;
    public string Connector { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}

public record KnowledgeAsset
{
    public Guid Id { get; init; }
    public Guid SourceId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? Summary { get; init; }
    public string Content { get; init; } = string.Empty;
    public string Language { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

public record Section
{
    public Guid Id { get; init; }
    public Guid AssetId { get; init; }
    public string Heading { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public int Order { get; init; }
    public string? SearchVector { get; set; }
}

public record Metadata
{
    public string? Author { get; init; }
    public DateTime? CreatedDate { get; init; }
    public DateTime? ModifiedDate { get; init; }
    public string? Keywords { get; init; }
    public string? Tags { get; init; }
}
