#!/bin/bash
# EC2 User Data Script - Run once on instance launch
# Installs Docker, Docker Compose, nginx, certbot, AWS CLI v2

set -e

# Update system
apt-get update -y
apt-get upgrade -y

# Install Docker
curl -fsSL https://get.docker.com | sh
usermod -aG docker ubuntu

# Install Docker Compose v2 (plugin)
apt-get install -y docker-compose-plugin

# Install nginx + certbot
apt-get install -y nginx certbot python3-certbot-nginx

# Install AWS CLI v2
curl "https://awscli.amazonaws.com/awscli-exe-linux-x86_64.zip" -o "awscliv2.zip"
unzip -o awscliv2.zip
./aws/install
rm -rf awscliv2.zip aws/

# Create app directory
mkdir -p /home/ubuntu/ai-mcp-platform
chown -R ubuntu:ubuntu /home/ubuntu/ai-mcp-platform

# Enable and start services
systemctl enable docker
systemctl enable nginx
systemctl start docker
systemctl start nginx

# Create nginx config template (will be updated by deploy)
cat > /etc/nginx/sites-available/ai-mcp <<'NGINX_EOF'
server {
    listen 80;
    server_name _;

    # Allow Let's Encrypt challenges
    location /.well-known/acme-challenge/ {
        root /var/www/html;
    }

    # Redirect HTTP to HTTPS (after cert is obtained)
    location / {
        return 301 https://$host$request_uri;
    }
}
NGINX_EOF

ln -sf /etc/nginx/sites-available/ai-mcp /etc/nginx/sites-enabled/
rm -f /etc/nginx/sites-enabled/default
nginx -t && systemctl reload nginx

# Create deploy directory
mkdir -p /home/ubuntu/ai-mcp-platform
chown -R ubuntu:ubuntu /home/ubuntu/ai-mcp-platform

# Create systemd service for auto-start on reboot
cat > /etc/systemd/system/ai-mcp-platform.service <<'SVC_EOF'
[Unit]
Description=AI MCP Platform
Requires=docker.service
After=docker.service

[Service]
Type=oneshot
RemainAfterExit=yes
WorkingDirectory=/home/ubuntu/ai-mcp-platform
ExecStart=/usr/bin/docker compose up -d
ExecStop=/usr/bin/docker compose down
User=ubuntu
Group=ubuntu

[Install]
WantedBy=multi-user.target
SVC_EOF

systemctl enable ai-mcp-platform.service

echo "EC2 setup complete. Ready for deployment."