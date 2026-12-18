namespace Hydroponics.App.Navigation;

public interface INavigationService
{
    string CurrentKey { get; }

    object CurrentPage { get; }

    /// <summary>Optional argument for the last navigation, such as a trend metric id.</summary>
    string? Argument { get; }

    IReadOnlyList<string> Keys { get; }

    void Navigate(string key, string? argument = null);

    event EventHandler? Navigated;
}
