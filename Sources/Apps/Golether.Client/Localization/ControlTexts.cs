using Avalonia.Controls;
using Avalonia.Threading;
using Golether.Localization;

namespace Golether.Client.Localization;

/// <summary>
/// Puts the texts the controls of Avalonia show by themselves (Cut, Copy and Paste of a text field, the commands of a
/// scroll bar) into the resources of an application in the current language, and renews them when the language
/// changes. Fluent takes these texts by resource keys of its own and has them only in English.
/// </summary>
public static class ControlTexts
{
    /// <summary>
    /// Gets the resource keys of Fluent with the keys of the language packs whose texts take their place.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Keys { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["StringTextFlyoutCutText"] = "Control.Text.Cut",
        ["StringTextFlyoutCopyText"] = "Control.Text.Copy",
        ["StringTextFlyoutPasteText"] = "Control.Text.Paste",
        ["StringScrollBarScrollHere"] = "Control.ScrollBar.ScrollHere",
        ["StringScrollBarTop"] = "Control.ScrollBar.Top",
        ["StringScrollBarBottom"] = "Control.ScrollBar.Bottom",
        ["StringScrollBarPageUp"] = "Control.ScrollBar.PageUp",
        ["StringScrollBarPageDown"] = "Control.ScrollBar.PageDown",
        ["StringScrollBarScrollUp"] = "Control.ScrollBar.ScrollUp",
        ["StringScrollBarScrollDown"] = "Control.ScrollBar.ScrollDown",
        ["StringScrollBarLeftEdge"] = "Control.ScrollBar.LeftEdge",
        ["StringScrollBarRightEdge"] = "Control.ScrollBar.RightEdge",
        ["StringScrollBarPageLeft"] = "Control.ScrollBar.PageLeft",
        ["StringScrollBarPageRight"] = "Control.ScrollBar.PageRight",
        ["StringScrollBarScrollLeft"] = "Control.ScrollBar.ScrollLeft",
        ["StringScrollBarScrollRight"] = "Control.ScrollBar.ScrollRight",
    };

    /// <summary>
    /// Puts the texts into the resources now and again on every change of the language. The resources of the
    /// application are looked at before those of its styles, so these texts win over the English ones of Fluent.
    /// </summary>
    /// <param name="resources">The resources of the application.</param>
    /// <param name="localizer">The localizer whose language is followed.</param>
    public static void Attach(IResourceDictionary resources, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(localizer);

        Apply(resources, localizer);

        localizer.LanguageChanged += (_, _) =>
        {
            // The language can be set while the application starts, off the UI thread; resources change on it.
            if (Dispatcher.UIThread.CheckAccess())
            {
                Apply(resources, localizer);
            }
            else
            {
                Dispatcher.UIThread.Post(() => Apply(resources, localizer));
            }
        };
    }

    /// <summary>
    /// Writes the texts of the current language into the resources.
    /// </summary>
    /// <param name="resources">The resources.</param>
    /// <param name="localizer">The localizer.</param>
    private static void Apply(IResourceDictionary resources, ILocalizer localizer)
    {
        foreach (var (resource, key) in Keys)
        {
            resources[resource] = localizer.Get(key);
        }
    }
}
