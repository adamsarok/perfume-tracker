#!/bin/sh
set -eu

# A mounted certificate directory selects HTTPS. Missing or unreadable
# certificates must fail startup instead of falling back to HTTP.
if [ -d /etc/nginx/ssl ]; then
    cat > /tmp/listener.conf <<'EOF'
listen 8443 ssl;
ssl_certificate /etc/nginx/ssl/myapp.local.pem;
ssl_certificate_key /etc/nginx/ssl/myapp.local-key.pem;
EOF
else
    echo 'listen 3000;' > /tmp/listener.conf
fi
