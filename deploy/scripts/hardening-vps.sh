#!/usr/bin/env bash
# Hardening da VPS Locaweb (Ubuntu 24.04) — Etapa 13.
# Uso: sudo bash deploy/scripts/hardening-vps.sh
# Idempotente: pode ser reexecutado após upgrades.
set -euo pipefail

if [[ "${EUID}" -ne 0 ]]; then
  echo "Execute como root (sudo bash deploy/scripts/hardening-vps.sh)." >&2
  exit 1
fi

# 1) Pacotes base
export DEBIAN_FRONTEND=noninteractive
apt-get update -y
apt-get install -y ufw fail2ban unattended-upgrades curl ca-certificates gnupg lsb-release

# 2) Firewall: SSH (22), HTTP (80) e HTTPS (443) apenas
ufw --force reset
ufw default deny incoming
ufw default allow outgoing
ufw allow OpenSSH
ufw allow 80/tcp
ufw allow 443/tcp
ufw allow 443/udp
ufw --force enable
ufw status verbose

# 3) fail2ban para SSH
cat > /etc/fail2ban/jail.local <<'EOF'
[sshd]
enabled = true
port = ssh
filter = sshd
maxretry = 5
findtime = 600
bantime = 3600
EOF
systemctl enable --now fail2ban
systemctl restart fail2ban
fail2ban-client status sshd || true

# 4) SSH: somente chave, sem root/X11/agent forwarding
SSHD=/etc/ssh/sshd_config
cp -n "${SSHD}" "${SSHD}.bak" 2>/dev/null || true
set_sshd() {
  local chave="$1" valor="$2"
  if grep -qE "^#?\s*${chave}\s+" "${SSHD}"; then
    sed -i -E "s|^#?\s*${chave}\s+.*|${chave} ${valor}|" "${SSHD}"
  else
    echo "${chave} ${valor}" >> "${SSHD}"
  fi
}
# BUG-091: só desliga senha se houver chave autorizada (não tranca o operador pra fora).
if grep -qE '^\s*(ssh-rsa|ssh-ed25519|ecdsa-sha2-|sk-)' "${HOME:-/root}/.ssh/authorized_keys" 2>/dev/null \
   || grep -qE '^\s*(ssh-rsa|ssh-ed25519|ecdsa-sha2-|sk-)' /root/.ssh/authorized_keys 2>/dev/null; then
  set_sshd PasswordAuthentication no
  echo "Chave autorizada detectada: PasswordAuthentication desligado."
else
  echo "AVISO: nenhuma chave em authorized_keys — mantendo PasswordAuthentication (instale a chave e rode de novo)." >&2
fi
set_sshd PubkeyAuthentication yes
set_sshd PermitRootLogin no
set_sshd X11Forwarding no
set_sshd AllowAgentForwarding no
sshd -t && systemctl restart ssh

# 5) Atualizações automáticas de segurança
dpkg-reconfigure -f noninteractive unattended-upgrades >/dev/null 2>&1 || true
cat > /etc/apt/apt.conf.d/20auto-upgrades <<'EOF'
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
APT::Periodic::AutocleanInterval "7";
EOF

# 6) Docker (se ainda não instalado) + daemon com rotação de log e live-restore
if ! command -v docker >/dev/null 2>&1; then
  curl -fsSL https://get.docker.com | sh
fi
mkdir -p /etc/docker
cat > /etc/docker/daemon.json <<'EOF'
{
  "log-driver": "json-file",
  "log-opts": {
    "max-size": "20m",
    "max-file": "5"
  },
  "live-restore": true
}
EOF
systemctl enable --now docker
systemctl restart docker || true

echo "Hardening concluído. Portas abertas: 22/80/443. SSH por chave apenas."
echo "Valide: sudo ufw status verbose; sudo fail2ban-client status sshd; sshd -T | grep -i passwordauth"
