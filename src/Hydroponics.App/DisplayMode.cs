namespace Hydroponics.App;

public enum DisplayMode
{
    /// <summary>Desktop development: a fixed 800x480 window.</summary>
    Windowed = 0,

    /// <summary>Fullscreen borderless window on X11, used when DRM is unavailable.</summary>
    X11Fullscreen = 1,

    /// <summary>Kiosk on the Pi: Avalonia DRM, no desktop.</summary>
    Drm = 2
}

public static class AppStartup
{
    public static DisplayMode Mode { get; set; } = DisplayMode.Windowed;

    public static bool SoftwareRendering { get; set; }

    public static string? DrmCard { get; set; }

    public static void Apply(DisplayChoice choice)
    {
        Mode = choice.Mode;
        SoftwareRendering = choice.SoftwareRendering;
        DrmCard = choice.DrmCard;
    }
}

public readonly record struct DisplayChoice(DisplayMode Mode, bool SoftwareRendering, string? DrmCard);

/// <summary>
/// Precedence: --x11, then --windowed, then --drm, then "no DISPLAY and no WAYLAND_DISPLAY on Linux" means DRM.
/// Anything else is the windowed desktop profile. --software asks the X11 backend for software Skia.
/// </summary>
public static class DisplayModeResolver
{
    public static DisplayChoice FromEnvironment(IReadOnlyList<string> args) =>
        Resolve(
            args,
            Environment.GetEnvironmentVariable("DISPLAY"),
            Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"),
            OperatingSystem.IsLinux());

    public static DisplayChoice Resolve(IReadOnlyList<string> args, string? display, string? wayland, bool isLinux)
    {
        DisplayMode mode;
        if (Has(args, "--x11"))
            mode = DisplayMode.X11Fullscreen;
        else if (Has(args, "--windowed"))
            mode = DisplayMode.Windowed;
        else if (Has(args, "--drm"))
            mode = DisplayMode.Drm;
        else if (isLinux && string.IsNullOrEmpty(display) && string.IsNullOrEmpty(wayland))
            mode = DisplayMode.Drm;
        else
            mode = DisplayMode.Windowed;

        return new DisplayChoice(mode, Has(args, "--software"), ValueAfter(args, "--drm-card"));
    }

    private static bool Has(IReadOnlyList<string> args, string flag)
    {
        foreach (var arg in args)
        {
            if (string.Equals(arg, flag, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static string? ValueAfter(IReadOnlyList<string> args, string flag)
    {
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.Ordinal))
                return args[i + 1];
        }

        return null;
    }
}
