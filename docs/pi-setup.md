# Raspberry Pi setup

The UI is a kiosk on the official 7" 800×480 DSI touchscreen. It draws with Avalonia's DRM backend (`Avalonia.LinuxFramebuffer`, `StartLinuxDrm`) and does not need a desktop. `--x11` is the fallback: a borderless fullscreen window with the cursor hidden.

Build on a machine with the .NET 11 SDK. The Pi only needs the published folder and a few system libraries. An x64 machine cannot run the arm64 binary; `publish-pi.sh` checks the ELF type and stops there.

## OS image

Use Raspberry Pi OS Lite, 64-bit (Bookworm or Trixie). Do not install the desktop. The Pi 4 and Pi 5 are both in scope; size the UI for the Pi 4.

Write the image, boot once, and create the user you will use for SSH. The kiosk itself runs as a separate system user, `hydro`, created by the install script.

## Display (KMS / DRM)

On Bookworm and later the firmware config is `/boot/firmware/config.txt`. On older images it is `/boot/config.txt`.

```
dtoverlay=vc4-kms-v3d
dtoverlay=vc4-kms-dsi-7inch
display_auto_detect=1
```

Leave `gpu_mem` unset, or set it no higher than 64. On Pi 4 and Pi 5 the KMS driver takes memory from CMA. A large legacy `gpu_mem` split only shrinks the RAM Linux can use.

The panel's native mode is 800×480. The DRM startup asks for that mode at scale 1. If the connector does not advertise it, Avalonia falls back to the preferred mode and the shell letterboxes the 800×480 UI on the canvas color instead of stretching it.

Opening DRM modesets a new scanout buffer, so the panel goes black from that moment until the app's first frame. That first frame is the designer's ready sequence (70 frames at 40 ms, embedded in the app as `Assets/Boot/ready-000.png` through `ready-069.png`). It plays once, holds the final Ready frame while the shell is built, then flips to the normal UI. A published build carries the frames inside the assembly; the install script does not copy them separately. Anything painted to `/dev/fb0` before this modeset, including the framebuffer handoff, stops being scanned out when Avalonia takes the card.

Confirm the device node after boot:

```bash
ls -l /dev/dri
```

`card0` is usual. If the panel is on another card, the unit can be changed to `ExecStart=/opt/hydroponics/Hydroponics.App --drm --drm-card /dev/dri/card1`.

The DRM device is group `video` or `render`. Input devices are group `input`. The service adds those groups for the `hydro` user.

## Packages

`scripts/install-pi.sh` installs these if they are missing:

- `libinput10`, `libudev1` — touch and other input
- `libdrm2`, `libgbm1`, `libegl1`, `libgles2` — DRM/EGL
- `libfontconfig1`, `libfreetype6` — Skia text
- `ca-certificates` — HTTPS to the backend, if the base URL is not plain HTTP on localhost

The published folder contains the .NET runtime and the Skia native library. Do not install the .NET SDK on the Pi unless you want to build there.

## Publish and install

On the build machine, from the repo root:

```bash
./scripts/publish-pi.sh
```

The output is `artifacts/linux-arm64/`. Copy that folder to the Pi, and copy the repo (or at least `scripts/install-pi.sh` and `deploy/hydroponics-ui.service`) next to it. On the Pi:

```bash
sudo ./scripts/install-pi.sh /path/to/linux-arm64
```

The script:

1. Installs the libraries above.
2. Creates the system user `hydro` (home `/var/lib/hydroponics`, no login shell) and adds it to `video`, `input`, and `render` when those groups exist.
3. Copies the publish folder to `/opt/hydroponics`, owned by `hydro`.
4. Installs `deploy/hydroponics-ui.service`, enables it, and restarts it.

The unit runs `/opt/hydroponics/Hydroponics.App --drm`, restarts on failure, and sets:

```
DOTNET_ENVIRONMENT=Production
DOTNET_gcServer=0
HYDROPONICS_USE_MOCK=false
HYDROPONICS_BASE_URL=http://192.168.1.112:8080
HYDROPONICS_API_KEY=
HYDROPONICS_TEMPERATURE_UNIT=Fahrenheit
```

Put the real API key in the unit (or a root-only drop-in in `/etc/systemd/system/hydroponics-ui.service.d/`) and run `systemctl daemon-reload`. An empty `HYDROPONICS_API_KEY` clears any key that was in appsettings.

To update, publish again, copy the new folder, and run the install script. It stops the service before replacing files.

## GitHub Releases updater

`deploy/install-updater.sh` installs `/usr/local/bin/hydroponics-ui-update` and a passwordless sudo rule for `samual`. Pushes to `main` publish a GitHub Release tagged `vMAJOR.MINOR.PATCH`, starting at `v1.0.0`. The updater downloads `hydroponics-ui-linux-arm64.tar.gz` from GitHub's latest release (`/releases/latest/download/`), verifies the published SHA-256, backs up `/opt/hydroponics`, and rolls back if `hydroponics-ui.service` does not stay active.

The tarball contains `linux-arm64/.release-version` (`vX.Y.Z`) and a root `.release-version`, so extracting it writes the version file even with an older updater that copies `linux-arm64/.` into `/opt/hydroponics`. Each release also publishes `release-info.json` with `version`, `commit`, `ref`, `builtAtUtc`, and `tarballSha256`. The same assets stay attached to the literal `latest` tag so a Pi that still downloads `/releases/download/latest/` keeps updating.

```bash
sudo ./deploy/install-updater.sh
hydroponics-ui-update --check
hydroponics-ui-update
hydroponics-ui-update --tag v1.0.0
```

`--check` prints the installed version from `/opt/hydroponics/.release-version` (or a 7-character SHA-256 when that file is missing) and the available `vX.Y.Z`. It exits 0 when the installed SHA-256 matches the release, 2 when an update is available, and 1 if GitHub cannot be reached. An offline check still prints the installed version and SHA-256. After a successful update the updater writes `/opt/hydroponics/.release-version`, `/opt/hydroponics/.release-info.json` when that metadata was fetched, and `/opt/hydroponics/.installed-sha256`.

The kiosk on the isolated AP cannot reach GitHub. The hydrotronics server copies a cached tarball to `/home/samual/incoming/` and runs:

```bash
hydroponics-ui-update --source /home/samual/incoming/hydroponics-ui-linux-arm64.tar.gz --sha256 <hex>
```

`--source` installs from that local file and skips every GitHub call. `--sha256` is a case-insensitive 64-character hex digest; a mismatch exits non-zero and leaves `/opt/hydroponics` unchanged. If `release-info.json` sits next to the tarball, the updater writes it as `/opt/hydroponics/.release-info.json`.

## Logs

```bash
journalctl -u hydroponics-ui -f
```

The process logs to stdout. A failed DRM open (permissions, wrong card, desktop already holding the connector) shows up there. `Restart=on-failure` and `RestartSec=3` bring it back.

## Touchscreen

DRM input defaults to libinput. Avalonia opens every `/dev/input/event*` node. The `hydro` user needs read access, which the `input` group provides.

Prefer libinput calibration over the evdev backend. A udev rule can set the libinput matrix (six numbers, row-major, applied to normalized 0–1 coordinates):

```
# /etc/udev/rules.d/99-hydro-touch.rules
ACTION=="add|change", KERNEL=="event*", ATTRS{name}=="*ft5x06*", ENV{LIBINPUT_CALIBRATION_MATRIX}="1 0 0 0 1 0"
```

Identity is `1 0 0 0 1 0`. A 180° flip of a normalized point is `-1 0 1 0 -1 1`. Reload with `udevadm control --reload && udevadm trigger`, then restart the service. Match `ATTRS{name}` to the name in `libinput list-devices` or `/proc/bus/input/devices`. The official 7" panel is commonly a `generic ft5x06` device. Confirm the name on the device you have; it varies by kernel.

If libinput cannot see the panel, switch the unit to evdev:

```
Environment=AVALONIA_USE_EVDEV=1
Environment=AVALONIA_EVDEV_DEVICE_touch=/dev/input/event0:type=touchscreen:calibration=-1,0,0,-1,800,480
```

`AVALONIA_EVDEV_DEVICE_*` must use that exact shape. `calibration` is Avalonia's matrix `m11,m12,m21,m22,offsetX,offsetY`, applied to raw axis units after the axis minimum is subtracted and before the point is scaled to the screen. For a 180° flip when the axis range is W by H:

```
-1, 0, 0, -1, W, H
```

W and H are the touch axis maximum minus minimum, which is often not 800 and 480. Read them from `evtest`. Identity (the default) is no `calibration` field. Find the event node with `evtest` or `cat /proc/bus/input/devices` and use that path. The example event number above is not universal.

There is no mouse cursor on DRM: Avalonia installs a stub cursor factory, and the kiosk path also sets the shell cursor to none. Do not run `unclutter`.

## Rotation

Rotate the panel in the overlay, not in the app. The app always lays out 800×480 upright.

```
dtoverlay=vc4-kms-dsi-7inch,invx,invy
```

`invx` and `invy` together are a 180° flip and they flip the touch coordinates with the picture. Use a calibration matrix only when the picture and the touch are still mirrored after that. A 90° rotation would swap the panel to 480×800, which this UI does not support.

## X11 fallback

If DRM will not start (another process holds the card, or you are debugging on a desktop image):

```bash
/opt/hydroponics/Hydroponics.App --x11
```

That is a borderless fullscreen window, cursor hidden. Add `--software` if the GL driver is the problem. The systemd unit should stay on `--drm` for the real kiosk.

## Desktop check, without a Pi

`dotnet run --project src/Hydroponics.App` opens the same shell in an 800×480 window against the mock. The headless test renders that shell and writes `artifacts/shell-800x480.png`.
