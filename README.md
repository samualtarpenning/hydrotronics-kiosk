# Hydrotronics kiosk

Touchscreen console for the strawberry tower. It runs on the garden Raspberry Pi with the official 7-inch display and only shows the garden. It does not keep a database and it does not talk to the ESP8266 boards. A later version will call the server Pi over HTTP.

This version ships `IGardenClient` and `MockGardenClient`. Moisture drifts, the clock moves, and the pump can be turned on and off. `Garden:BaseUrl` in `appsettings.json` is the address reserved for the server Pi. Nothing calls it yet. The System screen shows that address as sample data.

The window is **800×480**, borderless, and fullscreen, with no window chrome.

## Run on the Raspberry Pi

Build on a machine with the .NET 11 SDK and publish for 64-bit Raspberry Pi OS:

```bash
dotnet publish src/HydrotronicsKiosk/HydrotronicsKiosk.csproj \
  -c Release \
  -r linux-arm64 \
  --self-contained true \
  -o ./artifacts/linux-arm64
```

Copy `artifacts/linux-arm64` to the Pi. Avalonia still needs the usual native libraries:

```bash
sudo apt install libfontconfig1 libfreetype6 libx11-6 libice6 libsm6 libxcursor1 libxi6 libxrandr2 libxrender1
```

Start it from that folder so `appsettings.json` sits beside the executable:

```bash
chmod +x ./HydrotronicsKiosk
./HydrotronicsKiosk
```

The window is 800×480 and opens fullscreen on the official 7-inch panel.

## Desktop

```bash
dotnet run --project src/HydrotronicsKiosk -- --windowed
```

`--windowed` keeps the same 800×480 window without covering the monitor. `--view home`, `--view level`, or `--view system` chooses the first screen.

## Screens

- **Home** — tower health, each pocket's moisture, and when it was last watered.
- **Level** — one pocket, a large gauge, Water now, and that pocket's light.
- **System** — the three ESP8266 nodes (tower sensors, reservoir and pump, lights), the server address as sample data, and the reservoir.

Outfit and Fraunces are included under the SIL Open Font License. See `src/HydrotronicsKiosk/Assets/Fonts/`.
