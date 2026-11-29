using CommunityToolkit.Mvvm.ComponentModel;
using Golether.Core.Identity;

namespace Golether.Client.ViewModels;

/// <summary>
/// The choice of the participant who becomes the host when the host leaves: the participants that can lead the
/// others, and the one picked. Nothing can be chosen until a participant is picked.
/// </summary>
public sealed partial class ChooseHostViewModel : ObservableObject
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChooseHostViewModel"/> class.
    /// </summary>
    /// <param name="candidates">The participants that can lead the others, in the order of their tiles.</param>
    public ChooseHostViewModel(IReadOnlyList<ParticipantItemViewModel> candidates)
    {
        Candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
    }

    /// <summary>
    /// Gets the participants that can lead the others.
    /// </summary>
    public IReadOnlyList<ParticipantItemViewModel> Candidates { get; }

    /// <summary>
    /// Gets or sets the participant picked, or <see langword="null"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChoose))]
    public partial ParticipantItemViewModel? Selected { get; set; }

    /// <summary>
    /// Gets a value indicating whether a participant is picked and can be chosen.
    /// </summary>
    public bool CanChoose => Selected is not null;

    /// <summary>
    /// Gets the participant chosen, or <see langword="null"/> when none is picked.
    /// </summary>
    public PeerId? Chosen => Selected?.PeerId;
}
