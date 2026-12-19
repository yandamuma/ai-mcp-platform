#!/usr/bin/env pwsh
# One-command local test with existing PostgreSQL (Windows PowerShell)
# Usage: ./test-local.ps1

param()

$ErrorActionPreference = "Stop"

Write-Host "=== Local Development Test ===" -ForegroundColor Cyan

# Check .env.local exists
if (-not (Test-Path ".env.local")) {
    Write-Host "Creating .env.local from template..." -ForegroundColor Yellow
    Copy-Item ".env.local.template" ".env.local"
    Write-Host "⚠️  Edit .env.local with your PostgreSQL password and GitHub token" -ForegroundColor Yellow
    exit 1
}

# Load environment variables
$envContent = Get-Content ".env.local" -Raw
$envLines = $envContent -split "`n"
foreach ($line in $envLines) {
    $line = $line.Trim()
    if ($line -and !$line.StartsWith("#")) {
        $parts = $line -split "=", 2
        if ($parts.Count -eq 2) {
            $name = $parts[0].Trim()
            $value = $parts[1].Trim()
            [Environment]::SetEnvironmentVariable($name, $value, "Process")
        }
    }
}

$postgresPassword = $env:POSTGRES_PASSWORD
$apiKey = $env:API_KEY

if (-not $postgresPassword) {
    Write-Host "❌ POSTGRES_PASSWORD not set in .env.local" -ForegroundColor Red
    exit 1
}

Write-Host "Starting API container (using host PostgreSQL)..." -ForegroundColor Cyan
docker compose -f docker-compose.local.yml --env-file .env.local up -d --build

Write-Host "Waiting for API to be healthy..." -ForegroundColor Cyan
for ($i = 1; $i -le 30; $i++) {
    try {
        $response = Invoke-RestMethod -Uri "http://localhost:8080/health/live" -Method Get -ErrorAction Stop
        if ($response) {
            Write-Host "✅ API is healthy" -ForegroundColor Green
            break
        }
    } catch {
        Start-Sleep -Seconds 2
    }
}

Write-Host ""
Write-Host "=== Testing Endpoints ===" -ForegroundColor Cyan

$headers = @{ "X-Api-Key" = $apiKey }

Write-Host "1. Health Live:" -ForegroundColor Yellow
Invoke-RestMethod -Uri "http://localhost:8080/health/live" -Method Get -Headers $headers | ConvertTo-Json -Depth 5

Write-Host ""
Write-Host "2. Health Ready:" -ForegroundColor Yellow
Invoke-RestMethod -Uri "http://localhost:8080/health/ready" -Method Get -Headers $headers | ConvertTo-Json -Depth 5

Write-Host ""
Write-Host "3. Ingest Test:" -ForegroundColor Yellow
$ingestBody = @{ sourceType = "website"; source = "https://example.com" } | ConvertTo-Json
Invoke-RestMethod -Uri "http://localhost:8080/ingest" -Method Post -Headers $headers -Body $ingestBody -ContentType "application/json" | ConvertTo-Json -Depth 5

Write-Host ""
Write-Host "4. Search Test:" -ForegroundColor Yellow
Invoke-RestMethod -Uri "http://localhost:8080/search?q=test&limit=5" -Method Get -Headers $headers | ConvertTo-Json -Depth 5

Write-Host ""
Write-Host "=== All Tests Passed ===" -ForegroundColor Green
Write-Host "API running at: http://localhost:8080" -ForegroundColor Cyan
Write-Host "PostgreSQL: host.docker.internal:5432 (your local server)" -ForegroundColor Cyan
Write-Host ""
Write-Host "To stop: docker compose -f docker-compose.local.yml --env-file .env.local down" -ForegroundColor Yellow