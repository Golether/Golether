namespace Golether.Client.ViewModels;

/// <summary>
/// A participant in the choice of the new host: one that cannot lead the others is shown too, but cannot be picked,
/// so the host sees why nobody, or not everybody, is offered.
/// </summary>
/// <param name="Participant">The participant.</param>
/// <param name="Refusal">Why the participant cannot lead everybody of the session it would take over, or
/// <see langword="null"/> when it can.</param>
public sealed record HostChoiceItem(ParticipantItemViewModel Participant, string? Refusal)
{
    /// <summary>
    /// Gets a value indicating whether the participant can lead everybody of the session it would take over.
    /// </summary>
    public bool CanLead => Refusal is null;
}
