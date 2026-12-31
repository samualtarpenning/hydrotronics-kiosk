using System.Reflection;

namespace Hydroponics.App;

/// <summary>
/// Kiosk release version shown in the UI. Release builds stamp this from
/// <c>deploy/compute-version.sh</c>. A local build uses the project Version.
/// </summary>
public static class KioskVersion
{
    public static string Current { get; } = Read();

    private static string Read()
    {
        var assembly = typeof(KioskVersion).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var formatted = ViewModels.SystemFormat.ServerVersion(informational);
        if (formatted != ViewModels.SystemFormat.None)
            return formatted;

        var name = assembly.GetName().Version;
        return name is null
            ? ViewModels.SystemFormat.None
            : ViewModels.SystemFormat.ServerVersion($"{name.Major}.{name.Minor}.{name.Build}");
    }
}
