using Golether.Client.Enums;
using Golether.Core.Enums;
using Golether.Localization;
using Golether.Session;

namespace Golether.Client.ViewModels;

/// <summary>
/// Words the synchronization chip of a session. A participant sees its own drift from the host: there is one source
/// and it is the one followed. The host follows nobody, so its text (it goes only into the diagnostic report) tells
/// the worst drift among the participants.
/// </summary>
public static class SyncIndicator
{
    /// <summary>
    /// Describes the synchronization of a session that is under way (the waiting for admission is the caller's).
    /// </summary>
    /// <param name="snapshot">The session.</param>
    /// <param name="isHost">Whether this device is the host.</param>
    /// <param name="isEnded">Whether the film reached its end.</param>
    /// <returns>The text of the chip and the colour of its dot.</returns>
    public static (string Text, IndicatorLevel Level) Describe(SessionSnapshot snapshot, bool isHost, bool isEnded)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (snapshot.Playback?.State != PlayState.Playing)
        {
            return (Texts.Get(isEnded ? "Main.Sync.Ended" : "Main.Sync.Paused"), IndicatorLevel.Neutral);
        }

        var playing = snapshot.Participants.Where(p => p.Status?.Position is not null).ToArray();
        var followed = playing.Where(p => p.IsLocal != isHost).Select(p => p.Status!).ToArray();
        if (followed.Length == 0)
        {
            // Alone, the host has nobody to be in sync with: the drift of its own player is the engine's business.
            return isHost && playing.Length > 0
                ? (Texts.Get("Main.Sync.Playing"), IndicatorLevel.Good)
                : (Texts.Get("Main.Sync.Syncing"), IndicatorLevel.Neutral);
        }

        if (playing.Any(p => p.Status!.IsBuffering))
        {
            return (Texts.Get("Main.Sync.SomeoneBuffering"), IndicatorLevel.Warning);
        }

        var drift = followed.Max(s => s.Drift.Duration());
        return (Texts.Format("Main.Sync.InSync", Texts.Format("Format.Milliseconds", (int)drift.TotalMilliseconds)), DisplayFormat.DriftLevel(drift));
    }
}
