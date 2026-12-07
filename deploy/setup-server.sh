#!/usr/bin/env bash
# One-time setup for a fresh Ubuntu 24.04 droplet. Run as root: bash setup-server.sh
set -euo pipefail
DATA_ROOT=/mnt/volume-1796652293654/repairconnect
APP_DIR=/var/deployments/repairconnect

apt-get update
apt-get install -y docker.io docker-compose-v2 ufw
systemctl enable --now docker

# Data on the attached volume, owned by the users the containers run as
mkdir -p "$DATA_ROOT"/{mssql,app-data,keys}
chown -R 10001:0 "$DATA_ROOT/mssql"                       # SQL Server user
chown -R 1654:1654 "$DATA_ROOT/app-data" "$DATA_ROOT/keys"  # .NET "app" user

# User the GitHub Actions deploy job signs in as
id deploy >/dev/null 2>&1 || adduser --disabled-password --gecos "" deploy
usermod -aG docker deploy
mkdir -p /home/deploy/.ssh "$APP_DIR"
chmod 700 /home/deploy/.ssh
chown -R deploy:deploy /home/deploy/.ssh "$APP_DIR"

# Firewall: SSH and the app port only
ufw allow OpenSSH
ufw allow 8080/tcp
ufw --force enable

echo "Done. Next: put the deploy public key in /home/deploy/.ssh/authorized_keys and copy the files to $APP_DIR"
