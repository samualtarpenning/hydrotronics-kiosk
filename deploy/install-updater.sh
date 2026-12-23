#!/usr/bin/env bash
# One-time install of the kiosk updater and the passwordless sudo rule.
set -euo pipefail

if [[ "${EUID}" -ne 0 ]]; then
  echo "install-updater: run as root (sudo ./deploy/install-updater.sh)" >&2
  exit 1
fi

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SOURCE="${ROOT}/hydroponics-ui-update"
TARGET="/usr/local/bin/hydroponics-ui-update"
SUDOERS="/etc/sudoers.d/hydroponics-ui-update"

[[ -f "$SOURCE" ]] || { echo "install-updater: ${SOURCE} is missing" >&2; exit 1; }

install -m 0755 -o root -g root "$SOURCE" "$TARGET"

tmp="$(mktemp)"
cat > "$tmp" <<'EOF'
samual ALL=(root) NOPASSWD: /usr/local/bin/hydroponics-ui-update
EOF
install -m 0440 -o root -g root "$tmp" "$SUDOERS"
rm -f "$tmp"

if ! visudo -cf "$SUDOERS"; then
  rm -f "$SUDOERS"
  echo "install-updater: sudoers validation failed; removed ${SUDOERS}" >&2
  exit 1
fi

echo "Installed ${TARGET}"
echo "Usage:"
echo "  hydroponics-ui-update"
echo "  hydroponics-ui-update --check"
echo "  hydroponics-ui-update --tag v1.0.0"
echo "  hydroponics-ui-update --source /home/samual/incoming/hydroponics-ui-linux-arm64.tar.gz --sha256 <hex>"
