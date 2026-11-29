using Avalonia.Controls;
using Golether.Client.Localization;
using Golether.Localization;

namespace Golether.Client.Tests;

/// <summary>
/// Tests of <see cref="ControlTexts"/>: the texts the controls of Avalonia show by themselves come from the language
/// packs, not from the English of Fluent.
/// </summary>
public sealed class ControlTextsTests
{
    /// <summary>
    /// The language packs built into the application.
    /// </summary>
    private static readonly LanguageCatalog _catalog = LanguageCatalog.LoadEmbedded();

    /// <summary>
    /// Every text that takes the place of one of Fluent is in every language pack.
    /// </summary>
    [Fact]
    public void Keys_ExistInEveryLanguage()
    {
        foreach (var language in _catalog.Languages)
        {
            var pack = _catalog.Find(language.Code)!;
            foreach (var key in ControlTexts.Keys.Values)
            {
                Assert.True(pack.TryGet(key, out _), $"{language.Code}: {key}");
            }
        }
    }

    /// <summary>
    /// Attaching writes the texts of the current language under the resource keys of Fluent.
    /// </summary>
    [Fact]
    public void Attach_WritesTheTextsOfTheCurrentLanguage()
    {
        var localizer = new Localizer(_catalog, "ru");
        var resources = new ResourceDictionary();

        ControlTexts.Attach(resources, localizer);

        Assert.Equal(localizer.Get("Control.Text.Cut"), resources["StringTextFlyoutCutText"]);
        Assert.Equal(localizer.Get("Control.Text.Paste"), resources["StringTextFlyoutPasteText"]);
        Assert.Equal(ControlTexts.Keys.Count, resources.Count);
    }
}
