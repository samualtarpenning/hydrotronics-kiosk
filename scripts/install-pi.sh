#!/usr/bin/env bash
# Install a folder produced by publish-pi.sh onto a Raspberry Pi and enable the kiosk service.
# Run on the Pi as root. This does not build the app.
set -euo pipefail

if [[ "${EUID}" -ne 0 ]]; then
  echo "install-pi: run as root (sudo ./scripts/install-pi.sh <publish-dir>)" >&2
  exit 1
fi

PUBLISH_DIR="${1:-}"
if [[ -z "$PUBLISH_DIR" || ! -x "$PUBLISH_DIR/Hydroponics.App" ]]; then
  echo "usage: sudo ./scripts/install-pi.sh /path/to/linux-arm64-publish" >&2
  exit 1
fi

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
INSTALL_DIR=/opt/hydroponics
SERVICE_NAME=hydroponics-ui.service

export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y \
  libinput10 \
  libudev1 \
  libdrm2 \
  libgbm1 \
  libegl1 \
  libgles2 \
  libfontconfig1 \
  libfreetype6 \
  ca-certificates

if ! id hydro >/dev/null 2>&1; then
  useradd --system --create-home --home-dir /var/lib/hydroponics --shell /usr/sbin/nologin hydro
fi

for group in video input render; do
  if getent group "$group" >/dev/null; then
    usermod -aG "$group" hydro
  fi
done

if systemctl is-active --quiet "$SERVICE_NAME"; then
  systemctl stop "$SERVICE_NAME"
fi

rm -rf "$INSTALL_DIR"
install -d -o hydro -g hydro "$INSTALL_DIR"
cp -a "$PUBLISH_DIR"/. "$INSTALL_DIR"/
chown -R hydro:hydro "$INSTALL_DIR"
chmod 755 "$INSTALL_DIR/Hydroponics.App"

install -m 644 "$ROOT/deploy/hydroponics-ui.service" "/etc/systemd/system/$SERVICE_NAME"

# Plymouth plays the loading loop and parks on loading-000 for the app handover.
THEME_SRC="$ROOT/deploy/plymouth/hydrotronics"
if [[ -d "$THEME_SRC" ]]; then
  apt-get install -y plymouth plymouth-label || apt-get install -y plymouth
  install -d /usr/share/plymouth/themes/hydrotronics
  cp -a "$THEME_SRC"/. /usr/share/plymouth/themes/hydrotronics/
  if command -v plymouth-set-default-theme >/dev/null; then
    plymouth-set-default-theme -R hydrotronics || plymouth-set-default-theme hydrotronics
  fi
fi

systemctl daemon-reload
systemctl enable "$SERVICE_NAME"
systemctl restart "$SERVICE_NAME"

echo "Installed to $INSTALL_DIR and started $SERVICE_NAME"
echo "Logs: journalctl -u $SERVICE_NAME -f"
