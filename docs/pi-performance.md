# Raspberry Pi performance

These notes are for the Pi 4 and Pi 5 with the official 7" panel, which is the only display. They follow the design snapshot's performance guidance and the choices already made in this foundation. Measure on the device before treating a number as a limit. The Pi 4 is the one to size for.

## How the process draws

The service uses DRM (`StartLinuxDrm`) at 30 frames per second, scale 1, video mode 800×480. That skips the desktop compositor. The shell asks Skia to keep its GPU resource cache at 32 MB.

Server GC is off (`DOTNET_gcServer=0` in the unit, and `ServerGarbageCollection` is false in the project). A heap cap is not set. Turn one on only after you have a measured RSS, for example `DOTNET_GCHeapHardLimit=268435456` (256 MB) in a drop-in. A cap that is too low will crash the process on the first chart.

Working target: stay under about 200 MB RSS on a Pi 4 once the real screens exist. The foundation is well under that; the budget is for the screens that are not built yet.

If EGL misbehaves, run `--x11 --software` and compare frame time. For a mostly static UI the software rasterizer can be steadier. Do not pick it without measuring.

Leave `gpu_mem` unset or at most 64. KMS allocates from CMA; a large split only takes RAM away from the process.

## What the UI already avoids

Compiled bindings are on, and the view locator does not use reflection. Brushes in the theme are `StaticResource`. The provisional styles do not use blur or box shadows. The publish is a trimmed, self-contained, single-folder `linux-arm64` build. Assemblies that are unsafe to trim (Avalonia themes and framebuffer, Skia, SignalR, the HTTP resilience stack, this solution's own assemblies) are rooted. Bindings stay compiled so trimming does not have to preserve reflection bindings.

The provisional control styles do set `Opacity` on a few small controls (the large toggle, disabled states). That is not a full-screen opacity animation. If a later screen animates opacity, blur, or a drop shadow, expect extra offscreen passes on the Pi 4. Prefer flat colors and short transforms.

## When the real screens arrive

- Throttle sensor display updates to about 1 Hz. The status bar clock is the only 1-second timer in the shell today.
- Draw trends with one `DrawingContext` pass (grid, target band, one polyline). Hourly data is 24 or 168 points. Invalidate when the data changes, not on a timer.
- Keep the four main pages alive or recreate them without a transition. The dock already swaps a content control with no animation.
- Virtualize only a long alarm history.
- Do not put a chart in a `Viewbox`.
- Precompute display strings in the view model. `MeasurementDisplay` is the place for "No data" and for °F/°C, so a binding does not convert on every frame.

Inter is loaded from `Avalonia.Fonts.Inter` via `WithInterFont()`, with Noto Sans and DejaVu Sans as fallbacks that are already on Raspberry Pi OS. Do not enumerate system fonts at startup.
