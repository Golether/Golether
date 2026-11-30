using CommunityToolkit.Mvvm.ComponentModel;
using Golether.Core.Identity;

namespace Golether.Client.ViewModels;

/// <summary>
/// The choice of the participant who becomes the host when the host leaves: every other participant, those that can
/// lead the others pickable, and the one picked. Nothing can be chosen until a participant that can lead is picked.
/// </summary>
public sealed partial class ChooseHostViewModel : ObservableObject
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChooseHostViewModel"/> class.
    /// </summary>
    /// <param name="participants">The other participants, in the order of their tiles.</param>
    /// <param name="people">How many people the new host leads, itself included.</param>
    public ChooseHostViewModel(IReadOnlyList<ParticipantItemViewModel> participants, int people)
    {
        ArgumentNullException.ThrowIfNull(participants);

        Candidates = participants.Select(p => new HostChoiceItem(p, HostEligibility.Refusal(p.HostLimit, people))).ToArray();
    }

    /// <summary>
    /// Gets the other participants, each with whether it can lead the others.
    /// </summary>
    public IReadOnlyList<HostChoiceItem> Candidates { get; }

    /// <summary>
    /// Gets a value indicating whether some participant can lead the others; otherwise the choice says why nobody can.
    /// </summary>
    public bool HasCandidates => Candidates.Any(c => c.CanLead);

    /// <summary>
    /// Gets or sets the participant picked, or <see langword="null"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChoose))]
    [NotifyPropertyChangedFor(nameof(TunnelWarning))]
    public partial HostChoiceItem? Selected { get; set; }

    /// <summary>
    /// Gets the warning about the participants who came through the tunnel of this host and may drop out when the
    /// session goes to the one picked, or <see langword="null"/> when nobody came that way.
    /// </summary>
    public string? TunnelWarning => HandOverWarning.Describe(Candidates.Select(c => c.Participant), Selected?.Participant.PeerId);

    /// <summary>
    /// Gets a value indicating whether a participant that can lead is picked and can be chosen.
    /// </summary>
    public bool CanChoose => Selected is { CanLead: true };

    /// <summary>
    /// Gets the participant chosen, or <see langword="null"/> when none that can lead is picked.
    /// </summary>
    public PeerId? Chosen => Selected is { CanLead: true } picked ? picked.Participant.PeerId : null;
}
