using Golether.Core.Identity;
using Golether.Localization;

namespace Golether.Client.ViewModels;

/// <summary>
/// Warns the host that hands the session over about the participants who came through its tunnel: the tunnel leads to
/// this device only, and they may drop out instead of following the session to the new host.
/// </summary>
public static class HandOverWarning
{
    /// <summary>
    /// Describes who may drop out when the session goes to another host.
    /// </summary>
    /// <param name="participants">The other participants.</param>
    /// <param name="successor">The participant who becomes the host, or <see langword="null"/> when none is chosen yet;
    /// the new host does not move anywhere.</param>
    /// <returns>The warning, or <see langword="null"/> when nobody came through the tunnel.</returns>
    public static string? Describe(IEnumerable<ParticipantItemViewModel> participants, PeerId? successor)
    {
        ArgumentNullException.ThrowIfNull(participants);

        var names = participants
            .Where(p => p.IsTunnelled && p.PeerId != successor)
            .Select(p => p.Name)
            .ToArray();

        return names.Length == 0 ? null : Texts.Format("HandOver.TunnelWarning", string.Join(", ", names));
    }
}
