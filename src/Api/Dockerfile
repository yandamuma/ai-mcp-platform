# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files
COPY ["src/Core/Domain/EnterpriseKnowledgePlatform.Domain.csproj", "src/Core/Domain/"]
COPY ["src/Core/Contracts/EnterpriseKnowledgePlatform.Contracts.csproj", "src/Core/Contracts/"]
COPY ["src/Core/Application/EnterpriseKnowledgePlatform.Application.csproj", "src/Core/Application/"]
COPY ["src/Infrastructure/Persistence/EnterpriseKnowledgePlatform.Persistence.csproj", "src/Infrastructure/Persistence/"]
COPY ["src/Infrastructure/Search/EnterpriseKnowledgePlatform.Search.csproj", "src/Infrastructure/Search/"]
COPY ["src/Infrastructure/Storage/EnterpriseKnowledgePlatform.Storage.csproj", "src/Infrastructure/Storage/"]
COPY ["src/Connectors/Website/EnterpriseKnowledgePlatform.Connectors.Website.csproj", "src/Connectors/Website/"]
COPY ["src/Connectors/Markdown/EnterpriseKnowledgePlatform.Connectors.Markdown.csproj", "src/Connectors/Markdown/"]
COPY ["src/Connectors/Pdf/EnterpriseKnowledgePlatform.Connectors.Pdf.csproj", "src/Connectors/Pdf/"]
COPY ["src/Connectors/GitHub/EnterpriseKnowledgePlatform.Connectors.GitHub.csproj", "src/Connectors/GitHub/"]
COPY ["src/Api/EnterpriseKnowledgePlatform.Api.csproj", "src/Api/"]

# Restore dependencies
RUN dotnet restore "src/Api/EnterpriseKnowledgePlatform.Api.csproj"

# Copy source code
COPY . .

# Build and publish
WORKDIR "/src/src/Api"
RUN dotnet publish "EnterpriseKnowledgePlatform.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Install curl for health checks
RUN apt-get update && apt-get install -y curl && rm -rf /var/lib/apt/lists/*

# Create non-root user (useradd is available in Debian-based images)
RUN useradd --no-create-home --shell /bin/bash appuser && chown -R appuser:appuser /app
USER appuser

# Copy published app
COPY --from=build /app/publish .

# Environment variables
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

# Expose port
EXPOSE 8080

# Health check
HEALTHCHECK --interval=30s --timeout=10s --start-period=10s --retries=3 \
    CMD curl -f http://localhost:8080/health/ready || exit 1

# Run
ENTRYPOINT ["dotnet", "EnterpriseKnowledgePlatform.Api.dll"]