using Golether.Media.Streaming.Pacing;

namespace Golether.Media.Streaming.Tests;

/// <summary>
/// Tests of the floor that keeps the limits for the cameras from starving the film.
/// </summary>
public sealed class PlaybackFloorTests
{
    /// <summary>
    /// The size of a film of two hours at 5 Mbit/s, in bytes.
    /// </summary>
    private const long FILM = 5_000_000L / 8 * 7200;

    /// <summary>
    /// The duration of that film.
    /// </summary>
    private static readonly TimeSpan _duration = TimeSpan.FromHours(2);

    /// <summary>
    /// A full buffer of the player.
    /// </summary>
    private static readonly TimeSpan _full = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The lowest limit of the line (1 Mbit/s), which a long route used to keep the film at, does not hold a film of
    /// 5 Mbit/s back: it moves at its bitrate with the margin.
    /// </summary>
    [Fact]
    public void LowLimit_IsRaisedToTheBitrateWithTheMargin()
    {
        var bitrate = FILM / _duration.TotalSeconds;

        var rate = PlaybackFloor.Apply(TransferRateController.MIN_RATE, FILM, _duration, _full, starving: false);

        Assert.Equal((long)(bitrate * PlaybackFloor.MARGIN), rate);
    }

    /// <summary>
    /// A limit above the floor stays as it is: the floor only lifts.
    /// </summary>
    [Fact]
    public void HighLimit_StaysAsItIs()
    {
        const long HIGH = 10L * 1024 * 1024;

        Assert.Equal(HIGH, PlaybackFloor.Apply(HIGH, FILM, _duration, _full, starving: false));
    }

    /// <summary>
    /// A player about to run dry, one that waits for data or one that has not opened the film yet gets the pieces
    /// without any limit.
    /// </summary>
    [Fact]
    public void StarvingPlayer_GetsNoLimit()
    {
        var low = PlaybackFloor.LowBuffer - TimeSpan.FromSeconds(1);

        Assert.Null(PlaybackFloor.Apply(TransferRateController.MIN_RATE, FILM, _duration, low, starving: false));
        Assert.Null(PlaybackFloor.Apply(TransferRateController.MIN_RATE, FILM, _duration, _full, starving: true));
        Assert.Null(PlaybackFloor.Apply(null, FILM, _duration, _full, starving: false));
    }

    /// <summary>
    /// Without the size or the duration of the film the bitrate is not known, and the limit stays as it is.
    /// </summary>
    [Fact]
    public void UnknownBitrate_KeepsTheLimit()
    {
        Assert.Equal(TransferRateController.MIN_RATE, PlaybackFloor.Apply(TransferRateController.MIN_RATE, FILM, null, _full, starving: false));
        Assert.Equal(TransferRateController.MIN_RATE, PlaybackFloor.Apply(TransferRateController.MIN_RATE, 0, _duration, _full, starving: false));
        Assert.Equal(TransferRateController.MIN_RATE, PlaybackFloor.Apply(TransferRateController.MIN_RATE, FILM, TimeSpan.Zero, _full, starving: false));
    }
}
