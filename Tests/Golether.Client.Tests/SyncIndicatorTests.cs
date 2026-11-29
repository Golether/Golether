using Golether.Client.Enums;
using Golether.Client.ViewModels;
using Golether.Core.Data.Enums;
using Golether.Core.Enums;
using Golether.Core.Identity;
using Golether.Core.Playback;
using Golether.Core.Session;
using Golether.Localization;
using Golether.Session;

namespace Golether.Client.Tests;

/// <summary>
/// Tests of <see cref="SyncIndicator"/>: a participant sees its own drift from the host, the host the worst one.
/// </summary>
public sealed class SyncIndicatorTests
{
    /// <summary>
    /// The host.
    /// </summary>
    private static readonly PeerId _host = PeerId.Parse(new string('a', 64));

    /// <summary>
    /// This participant.
    /// </summary>
    private static readonly PeerId _me = PeerId.Parse(new string('b', 64));

    /// <summary>
    /// Another participant, further off than this one.
    /// </summary>
    private static readonly PeerId _other = PeerId.Parse(new string('c', 64));

    /// <summary>
    /// A participant is told its own drift, not the larger one of somebody else.
    /// </summary>
    [Fact]
    public void Participant_SeesItsOwnDrift()
    {
        var (text, level) = SyncIndicator.Describe(Snapshot(PlayState.Playing, hostIsLocal: false), isHost: false, isEnded: false);

        Assert.Equal(Texts.Format("Main.Sync.InSync", Texts.Format("Format.Milliseconds", 90)), text);
        Assert.Equal(IndicatorLevel.Good, level);
    }

    /// <summary>
    /// The host, which follows nobody, is told the worst drift among the participants (for the report).
    /// </summary>
    [Fact]
    public void Host_SeesTheWorstDrift()
    {
        var (text, level) = SyncIndicator.Describe(Snapshot(PlayState.Playing, hostIsLocal: true), isHost: true, isEnded: false);

        Assert.Equal(Texts.Format("Main.Sync.InSync", Texts.Format("Format.Milliseconds", 600)), text);
        Assert.Equal(IndicatorLevel.Warning, level);
    }

    /// <summary>
    /// A paused film tells the pause, a finished one its end, whoever looks.
    /// </summary>
    [Fact]
    public void Pause_TellsThePauseOrTheEnd()
    {
        var paused = Snapshot(PlayState.Paused, hostIsLocal: false);

        Assert.Equal(Texts.Get("Main.Sync.Paused"), SyncIndicator.Describe(paused, isHost: false, isEnded: false).Text);
        Assert.Equal(Texts.Get("Main.Sync.Ended"), SyncIndicator.Describe(paused, isHost: false, isEnded: true).Text);
    }

    /// <summary>
    /// Builds a session of the host, this participant 90 ms off and another one 600 ms off.
    /// </summary>
    /// <param name="state">The playback mode.</param>
    /// <param name="hostIsLocal">Whether the snapshot is taken on the host.</param>
    /// <returns>The snapshot.</returns>
    private static SessionSnapshot Snapshot(PlayState state, bool hostIsLocal)
        => new()
        {
            IsHost = hostIsLocal,
            State = SessionState.Active,
            SessionName = "Вечер кино",
            HostPeerId = _host,
            Participants =
            [
                View(_host, TimeSpan.Zero, hostIsLocal),
                View(_me, TimeSpan.FromMilliseconds(-90), !hostIsLocal),
                View(_other, TimeSpan.FromMilliseconds(600), false),
            ],
            Playback = PlaybackState.Initial(_host, 0) with { State = state, Position = TimeSpan.FromHours(1) },
        };

    /// <summary>
    /// Builds a participant with its status.
    /// </summary>
    /// <param name="peer">The participant.</param>
    /// <param name="drift">Its drift.</param>
    /// <param name="isLocal">Whether it is this device.</param>
    /// <returns>The entry.</returns>
    private static ParticipantView View(PeerId peer, TimeSpan drift, bool isLocal)
        => new(
            new ParticipantInfo(peer, peer.Value[..1], peer == _host),
            new ParticipantStatus { PeerId = peer, Position = TimeSpan.FromHours(1), Drift = drift },
            isLocal);
}
