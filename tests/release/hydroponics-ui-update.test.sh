#!/usr/bin/env bash
# Fixture tests for the kiosk updater. Curl, systemctl, and install paths are faked.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
UPDATER="${ROOT}/deploy/hydroponics-ui-update"
INSTALLER="${ROOT}/deploy/install-updater.sh"
SERVICE_USER="$(id -un)"

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

ok() {
  echo "ok: $*"
}

assert_eq() {
  local name="$1" expected="$2" actual="$3"
  if [[ "${expected}" != "${actual}" ]]; then
    printf 'FAIL: %s\nexpected: [%s]\nactual:   [%s]\n' "${name}" "${expected}" "${actual}" >&2
    exit 1
  fi
  ok "${name}"
}

assert_contains() {
  local name="$1" needle="$2" haystack="$3"
  if [[ "${haystack}" != *"${needle}"* ]]; then
    printf 'FAIL: %s missing [%s]\n---\n%s\n' "${name}" "${needle}" "${haystack}" >&2
    exit 1
  fi
  ok "${name}"
}

assert_not_contains() {
  local name="$1" needle="$2" haystack="$3"
  if [[ "${haystack}" == *"${needle}"* ]]; then
    printf 'FAIL: %s unexpectedly contains [%s]\n---\n%s\n' "${name}" "${needle}" "${haystack}" >&2
    exit 1
  fi
  ok "${name}"
}

FIXTURE=""
cleanup() {
  local status=$?
  if [[ -n "${FIXTURE}" && -d "${FIXTURE}" ]]; then
    rm -rf "${FIXTURE}"
  fi
  exit "${status}"
}
trap cleanup EXIT

bash -n "${UPDATER}"
bash -n "${INSTALLER}"
ok "bash -n updater and installer"

new_fixture() {
  if [[ -n "${FIXTURE}" && -d "${FIXTURE}" ]]; then
    rm -rf "${FIXTURE}"
  fi
  FIXTURE="$(mktemp -d)"
  mkdir -p \
    "${FIXTURE}/bin" \
    "${FIXTURE}/opt/hydroponics" \
    "${FIXTURE}/etc/systemd/system" \
    "${FIXTURE}/var/backups/hydroponics-ui" \
    "${FIXTURE}/incoming" \
    "${FIXTURE}/releases/latest" \
    "${FIXTURE}/releases/download/latest" \
    "${FIXTURE}/releases/download/v1.0.1"
  printf '%s\n' 'OLD' > "${FIXTURE}/opt/hydroponics/Hydroponics.App"
  printf '%s\n' 'LIVE' > "${FIXTURE}/opt/hydroponics/appsettings.json"
  printf '%s\n' 'oldshaoldshaoldshaoldshaoldshaoldshaoldshaoldshaoldshaoldshaolds' > "${FIXTURE}/opt/hydroponics/.installed-sha256"
  printf '%s\n' '[Unit]' > "${FIXTURE}/etc/systemd/system/hydroponics-ui.service"
  chmod 755 "${FIXTURE}/opt/hydroponics/Hydroponics.App"

  cat > "${FIXTURE}/bin/curl" <<EOF
#!/usr/bin/env bash
set -euo pipefail
fixture="${FIXTURE}"
log="\${HYDRO_FAKE_CURL_LOG:-${FIXTURE}/curl.log}"
out=""
url=""
args=("\$@")
i=0
while (( i < \${#args[@]} )); do
  arg="\${args[\$i]}"
  case "\${arg}" in
    -o)
      i=\$((i + 1))
      out="\${args[\$i]}"
      ;;
    http://*|https://*)
      url="\${arg}"
      ;;
  esac
  i=\$((i + 1))
done
if [[ -z "\${url}" ]]; then
  echo "curl fixture: no url" >&2
  exit 2
fi
printf '%s\n' "\${url}" >> "\${log}"
if [[ "\${HYDRO_FAKE_CURL_OFFLINE:-}" == 1 ]]; then
  echo "curl fixture: offline" >&2
  exit 7
fi
name="\${url##*/}"
src=""
case "\${url}" in
  */releases/latest/download/*)
    src="\${fixture}/releases/latest/\${name}"
    ;;
  */releases/download/latest/*)
    src="\${fixture}/releases/download/latest/\${name}"
    ;;
  */releases/download/v1.0.1/*)
    src="\${fixture}/releases/download/v1.0.1/\${name}"
    ;;
  *)
    src="\${fixture}/releases/latest/\${name}"
    ;;
esac
if [[ ! -f "\${src}" ]]; then
  echo "curl fixture: missing \${src}" >&2
  exit 22
fi
if [[ -z "\${out}" ]]; then
  echo "curl fixture: download without -o" >&2
  exit 2
fi
cp -a "\${src}" "\${out}"
exit 0
EOF

  cat > "${FIXTURE}/bin/systemctl" <<'EOF'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "${HYDRO_FAKE_SYSTEMCTL_LOG:?}"
case "${1:-}" in
  cat) exit 0 ;;
  is-active)
    if [[ "${HYDRO_FAKE_SERVICE_ACTIVE:-1}" == 1 ]]; then
      exit 0
    fi
    exit 3
    ;;
  *) exit 0 ;;
esac
EOF

  cat > "${FIXTURE}/bin/journalctl" <<'EOF'
#!/usr/bin/env bash
exit 0
EOF

  chmod 0755 "${FIXTURE}/bin/curl" "${FIXTURE}/bin/systemctl" "${FIXTURE}/bin/journalctl"
  : > "${FIXTURE}/curl.log"
  : > "${FIXTURE}/systemctl.log"
}

publish_tarball() {
  local dest="$1" marker="$2" version="${3:-}"
  local stage hash
  stage="$(mktemp -d)"
  mkdir -p "${stage}/linux-arm64"
  printf '%s\n' "${marker}" > "${stage}/linux-arm64/Hydroponics.App"
  chmod 755 "${stage}/linux-arm64/Hydroponics.App"
  printf '%s\n' 'BUNDLE' > "${stage}/linux-arm64/appsettings.json"
  if [[ -n "${version}" ]]; then
    printf '%s\n' "${version}" > "${stage}/linux-arm64/.release-version"
    printf '%s\n' "${version}" > "${stage}/.release-version"
  fi
  mkdir -p "$(dirname "${dest}")"
  if [[ -n "${version}" ]]; then
    tar -czf "${dest}" -C "${stage}" linux-arm64 .release-version
  else
    tar -czf "${dest}" -C "${stage}" linux-arm64
  fi
  hash="$(sha256sum "${dest}" | awk '{ print tolower($1) }')"
  rm -rf "${stage}"
  printf '%s' "${hash}"
}

write_release_info() {
  local dest="$1" version="$2" hash="$3"
  cat > "${dest}" <<EOF
{
  "version": "${version}",
  "commit": "abcdef1234567890abcdef1234567890abcdef12",
  "ref": "refs/heads/main",
  "builtAtUtc": "2026-12-23T00:00:00Z",
  "tarballSha256": "${hash}",
  "sha256": "${hash}",
  "asset": "hydroponics-ui-linux-arm64.tar.gz"
}
EOF
}

publish_github_release() {
  local marker="$1" version="${2:-v1.0.1}"
  local hash dest_dir
  hash="$(publish_tarball "${FIXTURE}/releases/latest/hydroponics-ui-linux-arm64.tar.gz" "${marker}" "${version}")"
  printf '%s  %s\n' "${hash}" "hydroponics-ui-linux-arm64.tar.gz" \
    > "${FIXTURE}/releases/latest/hydroponics-ui-linux-arm64.tar.gz.sha256"
  write_release_info "${FIXTURE}/releases/latest/release-info.json" "${version}" "${hash}"
  for dest_dir in "${FIXTURE}/releases/download/latest" "${FIXTURE}/releases/download/v1.0.1"; do
    cp -a "${FIXTURE}/releases/latest/hydroponics-ui-linux-arm64.tar.gz" "${dest_dir}/"
    cp -a "${FIXTURE}/releases/latest/hydroponics-ui-linux-arm64.tar.gz.sha256" "${dest_dir}/"
    cp -a "${FIXTURE}/releases/latest/release-info.json" "${dest_dir}/"
  done
  printf '%s' "${hash}"
}

run_update() {
  env \
    HYDROPONICS_UI_UPDATE_SKIP_ROOT_CHECK=1 \
    HYDROPONICS_UI_INSTALL_DIR="${FIXTURE}/opt/hydroponics" \
    HYDROPONICS_UI_SERVICE_FILE="${FIXTURE}/etc/systemd/system/hydroponics-ui.service" \
    HYDROPONICS_UI_BACKUP_ROOT="${FIXTURE}/var/backups/hydroponics-ui" \
    HYDROPONICS_UI_ENV_FILE="${FIXTURE}/etc/hydroponics/updater.env" \
    HYDROPONICS_UI_SERVICE_USER="${SERVICE_USER}" \
    HYDROPONICS_UI_HEALTH_WAIT_SECONDS=0 \
    HYDRO_FAKE_CURL_LOG="${FIXTURE}/curl.log" \
    HYDRO_FAKE_SYSTEMCTL_LOG="${FIXTURE}/systemctl.log" \
    HYDRO_FAKE_CURL_OFFLINE="${HYDRO_FAKE_CURL_OFFLINE:-0}" \
    HYDRO_FAKE_SERVICE_ACTIVE="${HYDRO_FAKE_SERVICE_ACTIVE:-1}" \
    PATH="${FIXTURE}/bin:${PATH}" \
    bash "${UPDATER}" "$@"
}

run_capture() {
  local expected_status="$1"
  shift
  local output status
  set +e
  output="$(run_update "$@" 2>"${FIXTURE}/err")"
  status=$?
  set -e
  if [[ "${status}" -ne "${expected_status}" ]]; then
    echo "stdout:" >&2
    printf '%s\n' "${output}" >&2
    echo "stderr:" >&2
    cat "${FIXTURE}/err" >&2
    echo "curl log:" >&2
    cat "${FIXTURE}/curl.log" >&2 || true
    fail "exit ${status}, expected ${expected_status} for: $*"
  fi
  printf '%s' "${output}"
}

help_text="$(HYDROPONICS_UI_UPDATE_SKIP_ROOT_CHECK=1 bash "${UPDATER}" --help)"
assert_contains "help mentions --source" "--source <file>" "${help_text}"
assert_contains "help mentions --sha256" "--sha256 <hex>" "${help_text}"
assert_contains "help mentions default latest release" "GitHub's latest vX.Y.Z release" "${help_text}"

new_fixture
hash="$(publish_github_release "NEW" "v1.0.1")"
printf '%s\n' "${hash}" > "${FIXTURE}/opt/hydroponics/.installed-sha256"
printf '%s\n' 'v1.0.1' > "${FIXTURE}/opt/hydroponics/.release-version"
: > "${FIXTURE}/curl.log"
check="$(run_capture 0 --check)"
assert_contains "github check up to date" "Up to date." "${check}"
assert_contains "github check installed version" "Installed version: v1.0.1" "${check}"
assert_contains "github check available version" "Available version: v1.0.1" "${check}"
if ! grep -q 'releases/latest/download/hydroponics-ui-linux-arm64.tar.gz.sha256' "${FIXTURE}/curl.log"; then
  cat "${FIXTURE}/curl.log" >&2
  fail "GitHub --check did not download the SHA-256 asset from releases/latest/download"
fi
ok "GitHub --check still talks to GitHub"

new_fixture
publish_github_release "NEW" "v1.0.1" >/dev/null
: > "${FIXTURE}/curl.log"
available="$(run_capture 2 --check)"
assert_contains "github check update available" "Update available." "${available}"
assert_contains "github check fallback installed sha" "Installed version: oldshao" "${available}"
assert_contains "github check available semver" "Available version: v1.0.1" "${available}"
ok "GitHub --check reports an available update"

new_fixture
HYDRO_FAKE_CURL_OFFLINE=1
offline_check="$(run_capture 1 --check)"
assert_contains "offline check installed sha" "Installed:" "${offline_check}"
assert_contains "offline check installed version fallback" "Installed version: oldshao" "${offline_check}"
assert_contains "offline check graceful message" "Could not reach GitHub to check for updates." "${offline_check}"
assert_eq "offline check leaves binary" "OLD" "$(tr -d '\n' < "${FIXTURE}/opt/hydroponics/Hydroponics.App")"
ok "offline --check degrades without crashing"
unset HYDRO_FAKE_CURL_OFFLINE

new_fixture
hash="$(publish_tarball "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" "LOCAL" "v1.0.1")"
write_release_info "${FIXTURE}/incoming/release-info.json" "v1.0.1" "${hash}"
: > "${FIXTURE}/curl.log"
: > "${FIXTURE}/systemctl.log"
installed="$(run_capture 0 --source "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" --sha256 "${hash}")"
assert_contains "local install source" "Installed local source" "${installed}"
assert_eq "local install binary" "LOCAL" "$(tr -d '\n' < "${FIXTURE}/opt/hydroponics/Hydroponics.App")"
assert_eq "local install hash file" "${hash}" "$(tr -d '[:space:]' < "${FIXTURE}/opt/hydroponics/.installed-sha256")"
assert_eq "local install version file" "v1.0.1" "$(tr -d '[:space:]' < "${FIXTURE}/opt/hydroponics/.release-version")"
assert_eq "local install preserves settings" "LIVE" "$(tr -d '\n' < "${FIXTURE}/opt/hydroponics/appsettings.json")"
if [[ ! -f "${FIXTURE}/opt/hydroponics/.release-info.json" ]]; then
  fail "--source with sibling release-info.json did not write .release-info.json"
fi
assert_contains "local install wrote release info version" '"version": "v1.0.1"' "$(cat "${FIXTURE}/opt/hydroponics/.release-info.json")"
if [[ -s "${FIXTURE}/curl.log" ]]; then
  cat "${FIXTURE}/curl.log" >&2
  fail "--source install called curl"
fi
ok "--source skips every GitHub call"
if ! grep -q 'stop hydroponics-ui.service' "${FIXTURE}/systemctl.log"; then
  cat "${FIXTURE}/systemctl.log" >&2
  fail "--source install did not stop the service"
fi
if ! grep -q 'start hydroponics-ui.service' "${FIXTURE}/systemctl.log"; then
  fail "--source install did not start the service"
fi
backup_count="$(find "${FIXTURE}/var/backups/hydroponics-ui" -mindepth 1 -maxdepth 1 -type d -name 'backup-*' | wc -l | tr -d '[:space:]')"
assert_eq "local install created a backup" "1" "${backup_count}"
ok "--source keeps backup and service restart behavior"

upper_hash="$(printf '%s' "${hash}" | tr '[:lower:]' '[:upper:]')"
: > "${FIXTURE}/systemctl.log"
already="$(run_capture 0 --source "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" --sha256 "${upper_hash}")"
assert_contains "uppercase sha accepted as already installed" "Already installed." "${already}"
if [[ -s "${FIXTURE}/systemctl.log" ]]; then
  cat "${FIXTURE}/systemctl.log" >&2
  fail "already-installed --source stopped the service"
fi
ok "--sha256 comparison is case-insensitive"

new_fixture
hash="$(publish_tarball "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" "LOCAL")"
wrong="0000000000000000000000000000000000000000000000000000000000000000"
set +e
mismatch_out="$(run_update --source "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" --sha256 "${wrong}" 2>"${FIXTURE}/err")"
mismatch_status=$?
set -e
if [[ "${mismatch_status}" -eq 0 ]]; then
  fail "SHA-256 mismatch was accepted: ${mismatch_out}"
fi
assert_contains "mismatch error" "SHA-256 mismatch" "$(cat "${FIXTURE}/err")"
assert_contains "mismatch leaves install untouched message" "was not changed" "$(cat "${FIXTURE}/err")"
assert_eq "mismatch leaves binary" "OLD" "$(tr -d '\n' < "${FIXTURE}/opt/hydroponics/Hydroponics.App")"
assert_eq "mismatch leaves hash file" "oldshaoldshaoldshaoldshaoldshaoldshaoldshaoldshaoldshaoldshaolds" "$(tr -d '[:space:]' < "${FIXTURE}/opt/hydroponics/.installed-sha256")"
if [[ -d "${FIXTURE}/var/backups/hydroponics-ui" ]] && find "${FIXTURE}/var/backups/hydroponics-ui" -mindepth 1 | grep -q .; then
  fail "SHA-256 mismatch created a backup"
fi
if [[ -s "${FIXTURE}/curl.log" ]]; then
  fail "SHA-256 mismatch called curl"
fi
ok "SHA-256 mismatch is rejected before touching the install"

new_fixture
hash="$(publish_tarball "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" "LOCAL" "v1.0.1")"
HYDRO_FAKE_CURL_OFFLINE=1
: > "${FIXTURE}/curl.log"
offline_install="$(run_capture 0 --source "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" --sha256 "${hash}")"
assert_eq "offline --source installs" "LOCAL" "$(tr -d '\n' < "${FIXTURE}/opt/hydroponics/Hydroponics.App")"
assert_eq "offline --source preserves tarball version" "v1.0.1" "$(tr -d '[:space:]' < "${FIXTURE}/opt/hydroponics/.release-version")"
if [[ -s "${FIXTURE}/curl.log" ]]; then
  cat "${FIXTURE}/curl.log" >&2
  fail "offline --source still called curl"
fi
ok "offline --source install skips GitHub"
unset HYDRO_FAKE_CURL_OFFLINE

new_fixture
hash="$(publish_tarball "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" "LOCAL" "v1.0.1")"
source_check="$(run_capture 2 --source "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" --sha256 "${hash}" --check)"
assert_contains "source check update available" "Update available." "${source_check}"
assert_contains "source check available version" "Available version: v1.0.1" "${source_check}"
if [[ -s "${FIXTURE}/curl.log" ]]; then
  fail "--source --check called curl"
fi
ok "--source --check compares the local tarball without GitHub"

new_fixture
publish_github_release "GITHUB" "v1.0.1" >/dev/null
: > "${FIXTURE}/curl.log"
github_install="$(run_capture 0)"
assert_contains "github install message" "Installed v1.0.1" "${github_install}"
assert_eq "github install binary" "GITHUB" "$(tr -d '\n' < "${FIXTURE}/opt/hydroponics/Hydroponics.App")"
assert_eq "github install version file" "v1.0.1" "$(tr -d '[:space:]' < "${FIXTURE}/opt/hydroponics/.release-version")"
if [[ ! -f "${FIXTURE}/opt/hydroponics/.release-info.json" ]]; then
  fail "GitHub install did not write .release-info.json"
fi
assert_contains "github install wrote release info" '"version": "v1.0.1"' "$(cat "${FIXTURE}/opt/hydroponics/.release-info.json")"
if ! grep -q 'releases/latest/download/hydroponics-ui-linux-arm64.tar.gz' "${FIXTURE}/curl.log"; then
  cat "${FIXTURE}/curl.log" >&2
  fail "GitHub install did not download the tarball from releases/latest/download"
fi
ok "GitHub install path uses releases/latest/download when --source is omitted"

new_fixture
publish_github_release "TAGGED" "v1.0.1" >/dev/null
: > "${FIXTURE}/curl.log"
tagged_install="$(run_capture 0 --tag v1.0.1)"
assert_contains "tagged install message" "Installed v1.0.1" "${tagged_install}"
assert_eq "tagged install binary" "TAGGED" "$(tr -d '\n' < "${FIXTURE}/opt/hydroponics/Hydroponics.App")"
if ! grep -q 'releases/download/v1.0.1/hydroponics-ui-linux-arm64.tar.gz' "${FIXTURE}/curl.log"; then
  cat "${FIXTURE}/curl.log" >&2
  fail "--tag v1.0.1 did not download from releases/download/v1.0.1"
fi
ok "--tag installs a specific semver release"

new_fixture
publish_github_release "LEGACY" "v1.0.1" >/dev/null
: > "${FIXTURE}/curl.log"
legacy_install="$(run_capture 0 --tag latest)"
assert_eq "legacy latest tag install binary" "LEGACY" "$(tr -d '\n' < "${FIXTURE}/opt/hydroponics/Hydroponics.App")"
if ! grep -q 'releases/download/latest/hydroponics-ui-linux-arm64.tar.gz' "${FIXTURE}/curl.log"; then
  cat "${FIXTURE}/curl.log" >&2
  fail "--tag latest did not download from the literal latest tag"
fi
ok "--tag latest still uses the compatibility tag"

new_fixture
# A tarball-root .release-version is enough for an existing updater that copies
# linux-arm64/., and the new updater also copies a root-only file.
stage="$(mktemp -d)"
mkdir -p "${stage}/linux-arm64"
printf '%s\n' 'ROOTVER' > "${stage}/linux-arm64/Hydroponics.App"
chmod 755 "${stage}/linux-arm64/Hydroponics.App"
printf '%s\n' 'v1.0.0' > "${stage}/.release-version"
tar -czf "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" -C "${stage}" linux-arm64 .release-version
rm -rf "${stage}"
root_hash="$(sha256sum "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" | awk '{ print tolower($1) }')"
root_install="$(run_capture 0 --source "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" --sha256 "${root_hash}")"
assert_eq "root release-version copied" "v1.0.0" "$(tr -d '[:space:]' < "${FIXTURE}/opt/hydroponics/.release-version")"
ok "tarball-root .release-version is preserved"

new_fixture
hash="$(publish_tarball "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" "BROKEN" "v1.0.1")"
HYDRO_FAKE_SERVICE_ACTIVE=0
set +e
rollback_out="$(run_update --source "${FIXTURE}/incoming/hydroponics-ui-linux-arm64.tar.gz" --sha256 "${hash}" 2>"${FIXTURE}/err")"
rollback_status=$?
set -e
HYDRO_FAKE_SERVICE_ACTIVE=1
if [[ "${rollback_status}" -eq 0 ]]; then
  fail "unhealthy --source update succeeded: ${rollback_out}"
fi
assert_contains "rollback log" "rolling back" "$(cat "${FIXTURE}/err")"
assert_eq "rollback restores binary" "OLD" "$(tr -d '\n' < "${FIXTURE}/opt/hydroponics/Hydroponics.App")"
assert_eq "rollback restores hash file" "oldshaoldshaoldshaoldshaoldshaoldshaoldshaoldshaoldshaoldshaolds" "$(tr -d '[:space:]' < "${FIXTURE}/opt/hydroponics/.installed-sha256")"
ok "--source health failure rolls back"
unset HYDRO_FAKE_SERVICE_ACTIVE

set +e
bad_sha="$(HYDROPONICS_UI_UPDATE_SKIP_ROOT_CHECK=1 bash "${UPDATER}" --source /tmp/missing.tar.gz --sha256 not-a-hash 2>&1)"
bad_sha_status=$?
set -e
if [[ "${bad_sha_status}" -eq 0 ]]; then
  fail "invalid --sha256 was accepted: ${bad_sha}"
fi
assert_contains "invalid sha message" "--sha256 must be a 64-character hex digest" "${bad_sha}"

set +e
sha_without_source="$(HYDROPONICS_UI_UPDATE_SKIP_ROOT_CHECK=1 bash "${UPDATER}" --sha256 0000000000000000000000000000000000000000000000000000000000000000 2>&1)"
sha_without_source_status=$?
set -e
if [[ "${sha_without_source_status}" -eq 0 ]]; then
  fail "--sha256 without --source was accepted: ${sha_without_source}"
fi
assert_contains "sha requires source" "--sha256 requires --source" "${sha_without_source}"

echo "hydroponics-ui-update tests passed"
