using Golether.Localization;

namespace Golether.Client.ViewModels;

/// <summary>
/// Tells whether a participant can lead a session, and why not: the host is told the reason before it hands the
/// session over.
/// </summary>
public static class HostEligibility
{
    /// <summary>
    /// Tells why a participant cannot lead a session of the given size.
    /// </summary>
    /// <param name="hostLimit">How many people the participant can lead, itself included; 0 when its application
    /// does not offer to lead at all (an earlier version, a browser).</param>
    /// <param name="people">How many people the new host would lead, itself included.</param>
    /// <returns>The reason, or <see langword="null"/> when the participant can lead them.</returns>
    public static string? Refusal(int hostLimit, int people)
    {
        if (hostLimit <= 0)
        {
            return Texts.Get("ChooseHost.UnsupportedVersion");
        }

        return hostLimit < people ? Texts.Format("ChooseHost.TooManyPeople", hostLimit) : null;
    }
}
