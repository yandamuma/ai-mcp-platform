#!/bin/bash
# Run on EC2 after first deploy to configure HTTPS with Let's Encrypt
# Usage: sudo ./setup-https.sh your-domain.com

set -e

DOMAIN="${1:-<your-domain.com>}"

if [[ "$DOMAIN" == "<your-domain.com>" ]]; then
    echo "Usage: sudo ./setup-https.sh your-domain.com"
    echo "Or for quick testing without domain: sudo ./setup-https.sh <ip>.nip.io"
    exit 1
fi

echo "Setting up HTTPS for $DOMAIN..."

# Update nginx config for domain
cat > /etc/nginx/sites-available/ai-mcp <<EOF
server {
    listen 80;
    server_name $DOMAIN;

    # Allow Let's Encrypt challenges
    location /.well-known/acme-challenge/ {
        root /var/www/html;
    }

    location / {
        proxy_pass http://localhost:8080;
        proxy_set_header Host \$host;
        proxy_set_header X-Real-IP \$remote_addr;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto \$scheme;

        # WebSocket support for MCP
        proxy_http_version 1.1;
        proxy_set_header Upgrade \$http_upgrade;
        proxy_set_header Connection "upgrade";

        # Timeouts
        proxy_connect_timeout 60s;
        proxy_send_timeout 60s;
        proxy_read_timeout 60s;
    }
}
EOF

nginx -t && systemctl reload nginx

# Get certificate
echo "Requesting Let's Encrypt certificate for $DOMAIN..."
certbot --nginx -d "$DOMAIN" --non-interactive --agree-tos --email admin@$DOMAIN --redirect

# Setup auto-renewal
systemctl enable certbot.timer
systemctl start certbot.timer

echo "HTTPS setup complete for $DOMAIN"
echo "Test: curl -H \"X-Api-Key: YOUR_KEY\" https://$DOMAIN/health/live"