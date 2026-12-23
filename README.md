# Strawberry hydroponics touch UI

Foundation for a fullscreen Avalonia UI that will run on a Raspberry Pi with the official 7" 800×480 touchscreen. The visual design is not final, so this repository is infrastructure and placeholder pages only. It does not implement the dashboard, trends, controls, or alarm screens.

The target framework is **net11.0** (SDK 11.0.101 was available). It is set once in `Directory.Build.props`. Avalonia is **11.3.23**, the latest stable 11.x release.

## Layout

| Project | Role |
|---|---|
| `src/Hydroponics.App` | Avalonia shell, theme tokens, navigation, generic host |
| `src/Hydroponics.Core` | Models, client interfaces, °F/°C conversion, VPD, grow-stage seed |
| `src/Hydroponics.ApiClient` | Typed REST client, SignalR client, config-selected mock |
| `tests/Hydroponics.Tests` | xUnit plus an Avalonia.Headless render of the shell |

The shell is an 800×480 letterbox. Each screen paints one 64 px top tab bar (Home, Trends, Controls, Alarms, System) plus status and clock. There is no bottom dock and no side rail. Theme tokens live in `src/Hydroponics.App/Themes` and control styles in `src/Hydroponics.App/Styles`. `App.axaml` merges them in that order.

Bindings are compiled (`AvaloniaUseCompiledBindingsByDefault`). The view locator is a direct table of page types, not reflection.

## Run on the desktop with the mock

The mock is the default. It does not open a socket. Only temperature and humidity are simulated (the DHT11). pH and air quality come back as **No data**. VPD is derived from temperature and humidity.

```bash
dotnet run --project src/Hydroponics.App
```

That uses the `Desktop 800x480` launch profile: a fixed 800×480 window and the mock. Equivalent arguments:

```bash
dotnet run --project src/Hydroponics.App -- --windowed
```

The window is 800×480 and cannot be resized, so layout matches the panel. Temperature on the status bar is **°F** unless `Hydroponics:TemperatureUnit` is `Celsius`. Readings inside the client stay in Celsius.

Other launch modes:

| Arguments | What you get |
|---|---|
| *(none, and `DISPLAY` or `WAYLAND_DISPLAY` is set)* | 800×480 window |
| `--windowed` | 800×480 window |
| `--x11` | Borderless fullscreen X11 window, cursor hidden. The UI stays 800×480 and is letterboxed if the monitor is larger |
| `--drm` | Avalonia DRM kiosk (`StartLinuxDrm`), no desktop. This is what the Pi service runs |
| `--software` | Ask the X11 backend for software Skia. Combine with `--x11` |
| `--drm-card /dev/dri/card1` | DRM device node, if the panel is not the default card |

If `DOTNET_ENVIRONMENT` is unset, the host uses **Development**, which keeps the mock on. The Pi service sets `Production`.

## Configuration

`src/Hydroponics.App/appsettings.json` (Development):

```json
{
  "Hydroponics": {
    "UseMock": true,
    "BaseUrl": "http://192.168.1.112:8080",
    "ApiKey": "",
    "TemperatureUnit": "Fahrenheit",
    "HubPath": "/hubs/live"
  }
}
```

Environment variables override the file. Both forms work; the short names win when both are set.

| Short variable | Standard variable | Setting |
|---|---|---|
| `HYDROPONICS_USE_MOCK` | `Hydroponics__UseMock` | `true` / `false` (also `1`/`0`, `yes`/`no`) |
| `HYDROPONICS_BASE_URL` | `Hydroponics__BaseUrl` | Backend origin, no path |
| `HYDROPONICS_API_KEY` | `Hydroponics__ApiKey` | Sent as `X-Api-Key`. An empty value clears the key |
| `HYDROPONICS_TEMPERATURE_UNIT` | `Hydroponics__TemperatureUnit` | `Fahrenheit` (default) or `Celsius` |
| `HYDROPONICS_HUB_PATH` | `Hydroponics__HubPath` | SignalR path, default `/hubs/live` |

`appsettings.Production.json` turns the mock off and points at `http://192.168.1.112:8080`. The systemd unit sets the same values explicitly.

## Tests

```bash
dotnet test
bash tests/release/hydroponics-ui-update.test.sh
```

Covers tab navigation, live-connection state, °F conversion, installed versus not installed, the 14-day strip, actuator timers, and headless renders of the screens at 800×480 under `artifacts/`. The shell tests cover the kiosk updater, including `--source`, SHA-256 mismatch rejection, and an offline `--check`.

## Raspberry Pi

See [docs/pi-setup.md](docs/pi-setup.md) for the image, KMS/DRM, touchscreen, install, and the `hydroponics-ui-update` helper (`--source` installs a local tarball when the kiosk has no internet). Performance notes are in [docs/pi-performance.md](docs/pi-performance.md). From a machine with the .NET 11 SDK:

```bash
./scripts/publish-pi.sh
sudo ./scripts/install-pi.sh ./artifacts/linux-arm64   # on the Pi
```

`publish-pi.sh` produces a self-contained, single-folder, trimmed `linux-arm64` build. It checks that the apphost is an aarch64 ELF. It does not run that binary.

Pushes to `main` publish a `vMAJOR.MINOR.PATCH` GitHub Release, starting at `v1.0.0`. See [docs/pi-setup.md](docs/pi-setup.md) for the Pi updater.

## API contract

The backend is being built in parallel and the contract is a draft (`X-Api-Contract: 0.1-draft`). [docs/api-client.md](docs/api-client.md) is the shape this client implements, written so the backend can reconcile against it.

## Not in this repository yet

- Final screens (home tiles, trends, manual controls, alarm list, stage editor, calibration).
- A locked backend contract. Paths, payloads, and hub method names will move.
- Dimming or speed. Lights, pump, fan, and exhaust are on/off only, on purpose.
- Any resolution other than 800×480.
- Running against a real ESP8266. The mock pretends the sensor node reports temperature and humidity and the relay node owns the four outputs.
