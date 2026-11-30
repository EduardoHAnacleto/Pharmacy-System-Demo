#!/usr/bin/env bash
#
# One-time setup of a fresh Lightsail instance (Ubuntu 24.04 LTS) for the
# storefront API. Paste it as the instance's launch script when creating it, or
# run it as root afterwards; running it again changes nothing that is already
# in place.
#
#   sudo DEPLOY_PUBLIC_KEY='ssh-ed25519 AAAA... ci' bash bootstrap.sh
#
# What it does, and nothing else:
#   - Docker Engine and the compose plugin, from Docker's own repository
#   - a swap file, so a memory spike slows the host down instead of killing MySQL
#   - unattended security updates, rebooting at REBOOT_TIME when a kernel needs it
#   - SSH by key only
#   - a `deploy` user for the CI, which can run storefront-deploy and nothing else
#   - /opt/storefront with a .env to fill in, and the daily backup timer
#
# It does not start the shop: the first deploy does that, once .env is filled
# in. deploy/README.md has the whole sequence.
set -euo pipefail

REPO_URL=${REPO_URL:-https://github.com/EduardoHAnacleto/Pharmacy-System.git}
BRANCH=${BRANCH:-main}
DEPLOY_PUBLIC_KEY=${DEPLOY_PUBLIC_KEY:-}
SWAP_SIZE=${SWAP_SIZE:-2G}
# UTC. 06:00 UTC is 03:00 in Brasília: the quietest hour for a shop there.
REBOOT_TIME=${REBOOT_TIME:-06:00}

ROOT=/opt/storefront
USER_NAME=deploy

say() { printf '\n==> %s\n' "$*"; }

[[ $EUID -eq 0 ]] || { echo "error: run as root (sudo)" >&2; exit 1; }
# shellcheck source=/dev/null
. /etc/os-release
[[ $ID == ubuntu ]] || echo "warning: written for Ubuntu 24.04; this is $PRETTY_NAME" >&2

export DEBIAN_FRONTEND=noninteractive

say "packages"
apt-get update -q
apt-get install -y -q ca-certificates curl git unattended-upgrades

say "Docker Engine, from download.docker.com"
# Ubuntu's own docker.io lags behind and ships no compose plugin.
if ! command -v docker >/dev/null || ! docker compose version >/dev/null 2>&1; then
  install -m 0755 -d /etc/apt/keyrings
  curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
  chmod a+r /etc/apt/keyrings/docker.asc
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu ${UBUNTU_CODENAME:-$VERSION_CODENAME} stable" \
    >/etc/apt/sources.list.d/docker.list
  apt-get update -q
  apt-get install -y -q docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
fi

# live-restore keeps the containers running while the daemon itself restarts -
# an upgrade of docker-ce would otherwise take the shop down with it. The log
# limits cover any container started outside the compose file, which sets its
# own.
if [[ ! -f /etc/docker/daemon.json ]]; then
  cat >/etc/docker/daemon.json <<'JSON'
{
  "live-restore": true,
  "log-driver": "json-file",
  "log-opts": { "max-size": "10m", "max-file": "3" }
}
JSON
fi
systemctl enable docker >/dev/null
systemctl restart docker

say "swap ($SWAP_SIZE)"
# Lightsail instances come without any. On 2 GB shared by MySQL and the API, a
# spike with no swap ends with the kernel killing the largest process: MySQL.
if ! swapon --show=NAME --noheadings | grep -qx /swapfile; then
  [[ -f /swapfile ]] || fallocate -l "$SWAP_SIZE" /swapfile
  chmod 600 /swapfile
  mkswap /swapfile >/dev/null
  swapon /swapfile
fi
grep -q '^/swapfile ' /etc/fstab || echo '/swapfile none swap sw 0 0' >>/etc/fstab
# Swap as a last resort, not a place to park the database's cache.
echo 'vm.swappiness = 10' >/etc/sysctl.d/90-storefront.conf
sysctl --quiet --load /etc/sysctl.d/90-storefront.conf

say "unattended security updates, rebooting at $REBOOT_TIME UTC when needed"
cat >/etc/apt/apt.conf.d/20auto-upgrades <<'CONF'
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
CONF
# A kernel fix only applies after a reboot; a minute of downtime at night beats
# running unpatched for months. The containers come back on their own.
cat >/etc/apt/apt.conf.d/52storefront-reboot <<CONF
Unattended-Upgrade::Automatic-Reboot "true";
Unattended-Upgrade::Automatic-Reboot-Time "$REBOOT_TIME";
CONF

say "SSH: keys only"
cat >/etc/ssh/sshd_config.d/60-storefront.conf <<'CONF'
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin no
CONF
sshd -t
systemctl reload ssh

say "the $USER_NAME user"
id "$USER_NAME" >/dev/null 2>&1 || useradd --create-home --shell /bin/bash "$USER_NAME"
# The docker group is root in all but name. This user has no password and its
# only key is held to storefront-deploy below.
usermod -aG docker "$USER_NAME"

install -d -m 0750 -o "$USER_NAME" -g "$USER_NAME" \
  "$ROOT" "$ROOT/releases" "$ROOT/state" "$ROOT/backups" "$ROOT/bin"

if [[ ! -f $ROOT/repo/HEAD ]]; then
  sudo -u "$USER_NAME" git clone --quiet --bare --filter=blob:none --branch "$BRANCH" "$REPO_URL" "$ROOT/repo"
fi
sudo -u "$USER_NAME" git -C "$ROOT/repo" fetch --quiet origin "+refs/heads/$BRANCH:refs/heads/$BRANCH"

from_repo() { sudo -u "$USER_NAME" git -C "$ROOT/repo" show "$BRANCH:deploy/lightsail/$1"; }

# The first copy; every clean deploy replaces it with its own.
if [[ ! -x $ROOT/bin/storefront-deploy ]]; then
  from_repo host/storefront-deploy >"$ROOT/bin/storefront-deploy"
  chown "$USER_NAME:$USER_NAME" "$ROOT/bin/storefront-deploy"
  chmod 0755 "$ROOT/bin/storefront-deploy"
fi

# Settings for the scripts: where to deploy from. A fork changes REPO_URL here.
if [[ ! -f $ROOT/deploy.conf ]]; then
  printf 'REPO_URL=%q\nBRANCH=%q\n' "$REPO_URL" "$BRANCH" >"$ROOT/deploy.conf"
  chown "$USER_NAME:$USER_NAME" "$ROOT/deploy.conf"
fi

if [[ ! -f $ROOT/.env ]]; then
  from_repo .env.example >"$ROOT/.env"
  chown "$USER_NAME:$USER_NAME" "$ROOT/.env"
  chmod 0600 "$ROOT/.env"
fi

if [[ -n $DEPLOY_PUBLIC_KEY ]]; then
  say "the CI's key, held to storefront-deploy"
  home=$(getent passwd "$USER_NAME" | cut -d: -f6)
  install -d -m 0700 -o "$USER_NAME" -g "$USER_NAME" "$home/.ssh"
  line="restrict,command=\"$ROOT/bin/storefront-deploy\" $DEPLOY_PUBLIC_KEY"
  keys=$home/.ssh/authorized_keys
  touch "$keys"
  grep -qxF "$line" "$keys" || echo "$line" >>"$keys"
  chown "$USER_NAME:$USER_NAME" "$keys"
  chmod 0600 "$keys"
fi

say "daily backup at 03:30 UTC"
cat >/etc/systemd/system/storefront-backup.service <<UNIT
[Unit]
Description=Storefront database backup
Requires=docker.service
After=docker.service

[Service]
Type=oneshot
User=$USER_NAME
ExecStart=$ROOT/current/bin/backup daily
UNIT
cat >/etc/systemd/system/storefront-backup.timer <<'UNIT'
[Unit]
Description=Daily storefront database backup

[Timer]
OnCalendar=*-*-* 03:30:00 UTC
RandomizedDelaySec=10m
Persistent=true

[Install]
WantedBy=timers.target
UNIT
systemctl daemon-reload
systemctl enable --now storefront-backup.timer >/dev/null

say "done"
cat <<NEXT
Next:
  1. Fill in $ROOT/.env (sudo -u $USER_NAME nano $ROOT/.env).
  2. In GitHub, set the LIGHTSAIL_KNOWN_HOSTS variable to this line, with the
     instance's static IP in front:

       <static IP> $(cut -d' ' -f1,2 /etc/ssh/ssh_host_ed25519_key.pub)

  3. Push to main, or run the Deploy workflow. deploy/README.md has the rest.
NEXT
