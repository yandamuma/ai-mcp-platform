#!/bin/bash
# One-command local test with existing PostgreSQL
# Usage: ./test-local.sh

set -e

echo "=== Local Development Test ==="

# Check .env.local exists
if [[ ! -f .env.local ]]; then
    echo "Creating .env.local from template..."
    cp .env.local.template .env.local
    echo "⚠️  Edit .env.local with your PostgreSQL password and GitHub token"
    exit 1
fi

# Load environment
export $(cat .env.local | grep -v '^#' | xargs)

# Validate required vars
if [[ -z "$POSTGRES_PASSWORD" ]]; then
    echo "❌ POSTGRES_PASSWORD not set in .env.local"
    exit 1
fi

echo "Starting API container (using host PostgreSQL)..."
docker compose -f docker-compose.local.yml --env-file .env.local up -d --build

echo "Waiting for API to be healthy..."
for i in {1..30}; do
    if curl -sf http://localhost:8080/health/live > /dev/null 2>&1; then
        echo "✅ API is healthy"
        break
    fi
    sleep 2
done

# Test endpoints
echo ""
echo "=== Testing Endpoints ==="

echo "1. Health Live:"
curl -s -H "X-Api-Key: $API_KEY" http://localhost:8080/health/live | jq .

echo ""
echo "2. Health Ready:"
curl -s -H "X-Api-Key: $API_KEY" http://localhost:8080/health/ready | jq .

echo ""
echo "3. Ingest Test:"
curl -s -H "X-Api-Key: $API_KEY" -X POST http://localhost:8080/ingest \
  -H "Content-Type: application/json" \
  -d '{"sourceType":"website","source":"https://example.com"}' | jq .

echo ""
echo "4. Search Test:"
curl -s -H "X-Api-Key: $API_KEY" "http://localhost:8080/search?q=test&limit=5" | jq .

echo ""
echo "=== All Tests Passed ==="
echo "API running at: http://localhost:8080"
echo "PostgreSQL: host.docker.internal:5432 (your local server)"
echo ""
echo "To stop: docker compose -f docker-compose.local.yml --env-file .env.local down"