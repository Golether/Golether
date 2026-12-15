using Golether.Core.Data.Enums;

namespace Golether.Media.Conference;

/// <summary>
/// Chooses the camera quality for one participant from the network statistics of the connection to them.
/// </summary>
/// <remarks>
/// <para>
/// Losses or a growing queue lower the quality quickly (two bad samples); a good connection restores it slowly
/// (five good samples), so the picture does not flicker between the two.
/// </para>
/// <para>
/// A long round trip alone says nothing about the room on the line: a participant on another continent or on a
/// mobile network has 300–500 ms of it even on an empty line. So the queue is judged as the round trip above the
/// smallest one of the latest samples, the line itself; only a round trip no conversation survives counts on its own.
/// With a fixed bound such a participant was sent the economy picture all the time and never got the full one back.
/// </para>
/// </remarks>
public sealed class VideoQualityPolicy
{
    /// <summary>
    /// The packet loss that counts as bad.
    /// </summary>
    public const double BAD_LOSS = 0.05;

    /// <summary>
    /// The packet loss that counts as good.
    /// </summary>
    public const double GOOD_LOSS = 0.01;

    /// <summary>
    /// The queue above the usual round trip that counts as bad, in seconds.
    /// </summary>
    public const double BAD_QUEUE = 0.25;

    /// <summary>
    /// The queue above the usual round trip that counts as good, in seconds.
    /// </summary>
    public const double GOOD_QUEUE = 0.1;

    /// <summary>
    /// The round trip that counts as bad whatever the usual one is, in seconds.
    /// </summary>
    public const double BAD_ROUND_TRIP = 1.5;

    /// <summary>
    /// Consecutive bad samples before lowering the quality.
    /// </summary>
    public const int SAMPLES_TO_LOWER = 2;

    /// <summary>
    /// Consecutive good samples before raising the quality.
    /// </summary>
    public const int SAMPLES_TO_RAISE = 5;

    /// <summary>
    /// The number of the latest round trips whose smallest one is the usual round trip of the line: five minutes of
    /// samples every two seconds, so a route that got slower for good is not taken for a queue for ever.
    /// </summary>
    public const int BASE_SAMPLES = 150;

    /// <summary>
    /// The latest round trips in seconds, the newest last.
    /// </summary>
    private readonly Queue<double> _roundTrips = new();

    /// <summary>
    /// The consecutive bad samples.
    /// </summary>
    private int _bad;

    /// <summary>
    /// The consecutive good samples.
    /// </summary>
    private int _good;

    /// <summary>
    /// Gets the current quality.
    /// </summary>
    public VideoQuality Quality { get; private set; } = VideoQuality.High;

    /// <summary>
    /// Takes a statistics sample.
    /// </summary>
    /// <param name="fractionLost">The share of lost packets reported by the participant (0–1), when known.</param>
    /// <param name="roundTrip">The round trip in seconds, when known.</param>
    /// <returns><see langword="true"/> when the quality changed.</returns>
    public bool Update(double? fractionLost, double? roundTrip)
    {
        if (fractionLost is null && roundTrip is null)
        {
            return false;
        }

        var queue = roundTrip is { } current ? QueueOf(current) : 0;
        var bad = fractionLost >= BAD_LOSS || queue >= BAD_QUEUE || roundTrip >= BAD_ROUND_TRIP;
        var good = (fractionLost ?? 0) <= GOOD_LOSS && queue < GOOD_QUEUE && (roundTrip ?? 0) < BAD_ROUND_TRIP;
        _bad = bad ? _bad + 1 : 0;
        _good = good ? _good + 1 : 0;

        var next = Quality switch
        {
            VideoQuality.High when _bad >= SAMPLES_TO_LOWER => VideoQuality.Low,
            VideoQuality.Low when _good >= SAMPLES_TO_RAISE => VideoQuality.High,
            _ => Quality,
        };
        if (next == Quality)
        {
            return false;
        }

        Quality = next;
        _bad = 0;
        _good = 0;
        return true;
    }

    /// <summary>
    /// Checks whether an encoded VP8 frame is a key frame, so a new stream can start with it.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns><see langword="true"/> for a key frame.</returns>
    public static bool IsVp8KeyFrame(ReadOnlySpan<byte> frame)
        => frame.Length >= 10 && (frame[0] & 1) == 0 && frame[3] == 0x9D && frame[4] == 0x01 && frame[5] == 0x2A;

    /// <summary>
    /// Adds a round trip to the history and returns the queue: the round trip above the usual one.
    /// </summary>
    /// <param name="roundTrip">The round trip in seconds.</param>
    /// <returns>The queue in seconds.</returns>
    private double QueueOf(double roundTrip)
    {
        if (!double.IsFinite(roundTrip) || roundTrip <= 0)
        {
            return 0;
        }

        _roundTrips.Enqueue(roundTrip);
        if (_roundTrips.Count > BASE_SAMPLES)
        {
            _roundTrips.Dequeue();
        }

        return roundTrip - _roundTrips.Min();
    }
}
