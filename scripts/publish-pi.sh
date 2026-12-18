#!/usr/bin/env bash
# Publish a self-contained, single-folder, trimmed linux-arm64 build for the Pi.
# This script does not run the binary. An x64 machine cannot execute the arm64 apphost.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="${1:-"$ROOT/artifacts/linux-arm64"}"

if ! command -v dotnet >/dev/null 2>&1; then
  if [[ -x "${HOME}/.dotnet/dotnet" ]]; then
    export PATH="${HOME}/.dotnet:${PATH}"
    export DOTNET_ROOT="${HOME}/.dotnet"
  else
    echo "publish-pi: dotnet was not found on PATH" >&2
    exit 1
  fi
fi

rm -rf "$OUT"
mkdir -p "$OUT"

dotnet publish "$ROOT/src/Hydroponics.App/Hydroponics.App.csproj" \
  -c Release \
  -r linux-arm64 \
  --self-contained true \
  -p:PublishTrimmed=true \
  -p:TrimMode=partial \
  -p:PublishSingleFile=false \
  -p:DebugType=none \
  -p:DebugSymbols=false \
  -p:SatelliteResourceLanguages=en \
  -o "$OUT"

if [[ ! -x "$OUT/Hydroponics.App" ]]; then
  echo "publish-pi: $OUT/Hydroponics.App is missing" >&2
  exit 1
fi

if ! file "$OUT/Hydroponics.App" | grep -Eq 'ARM aarch64|aarch64'; then
  echo "publish-pi: apphost is not a linux-arm64 executable" >&2
  file "$OUT/Hydroponics.App" >&2 || true
  exit 1
fi

echo "Published linux-arm64 build to $OUT"
echo "Install on the Pi with: sudo ./scripts/install-pi.sh $OUT"
