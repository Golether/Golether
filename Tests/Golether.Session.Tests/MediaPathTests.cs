using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Golether.Core.Data.Enums;
using Golether.Core.Identity;
using Golether.Media.Conference;
using Golether.Security.Identity;

namespace Golether.Session.Tests;

/// <summary>
/// Tests of how the measurements of the cameras and voices tell the file to make room.
/// </summary>
public sealed class MediaPathTests
{
    /// <summary>
    /// The usual round trip of the connection, through the relay of the host to a far participant.
    /// </summary>
    private static readonly TimeSpan _line = TimeSpan.FromMilliseconds(220);

    /// <summary>
    /// The participant on the other side.
    /// </summary>
    private readonly PeerId _peer = PeerIdOf(DeviceIdentity.CreateNew(TimeProvider.System));

    /// <summary>
    /// A connection keeps being well with its usual round trip and small changes of it.
    /// </summary>
    [Fact]
    public void Monitor_TakesTheUsualRoundTripAsWell()
    {
        var monitor = new MediaPathMonitor(new FakeTimeProvider());

        Assert.False(monitor.IsStrained(Sample(_line)));
        Assert.False(monitor.IsStrained(Sample(_line + TimeSpan.FromMilliseconds(60))));
        Assert.False(monitor.IsStrained(new MediaPathSample(_peer, 0.01, _line)));
    }

    /// <summary>
    /// A queue above the usual round trip, a round trip at which the cameras go economy, or many losses mean the
    /// connection suffers.
    /// </summary>
    [Fact]
    public void Monitor_SeesQueuesAndLosses()
    {
        var monitor = new MediaPathMonitor(new FakeTimeProvider());
        monitor.IsStrained(Sample(_line));

        Assert.True(monitor.IsStrained(Sample(_line + MediaPathMonitor.QueueLimit)));
        Assert.True(new MediaPathMonitor(new FakeTimeProvider()).IsStrained(Sample(MediaPathMonitor.RoundTripLimit)));
        Assert.True(monitor.IsStrained(new MediaPathSample(_peer, VideoQualityPolicy.BAD_LOSS, null)));
    }

    /// <summary>
    /// Values from the other side that cannot be measurements are not taken for a queue or a loss.
    /// </summary>
    [Fact]
    public void Monitor_IgnoresImpossibleValues()
    {
        var monitor = new MediaPathMonitor(new FakeTimeProvider());

        Assert.False(monitor.IsStrained(new MediaPathSample(_peer, double.NaN, TimeSpan.FromMinutes(5))));
        Assert.False(monitor.IsStrained(new MediaPathSample(_peer, null, TimeSpan.FromMilliseconds(-5))));
        Assert.False(monitor.IsStrained(new MediaPathSample(_peer, null, null)));
    }

    /// <summary>
    /// A connection that came up anew may take a slower way; its new round trip is not taken for a queue.
    /// </summary>
    [Fact]
    public void Monitor_ForgetsTheUsualRoundTripOfANewConnection()
    {
        var monitor = new MediaPathMonitor(new FakeTimeProvider());
        monitor.IsStrained(Sample(TimeSpan.FromMilliseconds(40)));

        monitor.Forget(_peer);

        Assert.False(monitor.IsStrained(Sample(_line)));
    }

    /// <summary>
    /// The link of the session passes each measurement on with the judgement, and forgets the usual round trip of a
    /// connection that came up again.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Link_TellsTheSessionWhetherTheConnectionSuffers()
    {
        var conference = new FakeConference();
        var self = PeerIdOf(DeviceIdentity.CreateNew(TimeProvider.System));
        await using var link = new ConferenceLink(conference, self, _ => Task.CompletedTask, NullLogger.Instance, new FakeTimeProvider());
        var judged = new ConcurrentQueue<(PeerId Peer, bool Strained)>();
        link.PathMeasured += (peer, strained) => judged.Enqueue((peer, strained));

        conference.Measure(Sample(TimeSpan.FromMilliseconds(40)));
        link.Start();
        conference.Measure(Sample(TimeSpan.FromMilliseconds(40)));
        conference.Measure(Sample(_line));
        conference.ChangeLink(new MediaLinkChange(_peer, MediaLinkState.Connected, WasLost: true));
        conference.Measure(Sample(_line));
        conference.Measure(Sample(_line) with { Peer = self });

        Assert.Equal([(_peer, false), (_peer, true), (_peer, false)], judged);
    }

    /// <summary>
    /// Makes a measurement of the round trip of the participant without losses.
    /// </summary>
    /// <param name="roundTrip">The round trip.</param>
    /// <returns>The measurement.</returns>
    private MediaPathSample Sample(TimeSpan roundTrip) => new(_peer, 0, roundTrip);

    /// <summary>
    /// Gets the identifier of a device.
    /// </summary>
    /// <param name="identity">The device.</param>
    /// <returns>The identifier.</returns>
    private static PeerId PeerIdOf(DeviceIdentity identity) => identity.PeerId;
}
