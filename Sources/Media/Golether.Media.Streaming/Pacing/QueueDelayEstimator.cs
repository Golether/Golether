namespace Golether.Media.Streaming.Pacing;

/// <summary>
/// Tells how long the queue on a line is from its round trips: the smallest round trip of the last minutes is the line
/// itself, the current one above it is the queue (the base and current delays of LEDBAT, RFC 6817).
/// </summary>
public sealed class QueueDelayEstimator
{
    /// <summary>
    /// The number of the latest round trips whose smallest one is taken as the current: one late reply is noise.
    /// </summary>
    public const int CURRENT_SAMPLES = 2;

    /// <summary>
    /// The number of periods whose smallest round trips make the base of the line.
    /// </summary>
    public const int BASE_PERIODS = 10;

    /// <summary>
    /// The length of one period of the base history: a base older than ten of them is forgotten, so a line that got
    /// slower for good (another route) is not taken for a queue forever.
    /// </summary>
    public static readonly TimeSpan BasePeriod = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The source of time.
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// The smallest round trip of each of the latest periods, the newest last.
    /// </summary>
    private readonly LinkedList<(long Start, TimeSpan Smallest)> _base = new();

    /// <summary>
    /// The latest round trips, the newest last.
    /// </summary>
    private readonly Queue<TimeSpan> _current = new();

    /// <summary>
    /// The number of the latest round trips whose smallest one is taken as the current.
    /// </summary>
    private readonly int _currentSamples;

    /// <summary>
    /// Initializes a new instance of the <see cref="QueueDelayEstimator"/> class.
    /// </summary>
    /// <param name="timeProvider">The source of time, the system one by default.</param>
    /// <param name="currentSamples">The number of the latest round trips whose smallest one is the current: more
    /// smooth out noise of frequent measurements, one answers at once to rare ones.</param>
    public QueueDelayEstimator(TimeProvider? timeProvider = null, int currentSamples = CURRENT_SAMPLES)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(currentSamples, 1);

        _timeProvider = timeProvider ?? TimeProvider.System;
        _currentSamples = currentSamples;
    }

    /// <summary>
    /// Adds a round trip to the history and returns the delay of the queue: the current round trip above the base.
    /// Not thread-safe: the owner guards it.
    /// </summary>
    /// <param name="roundTrip">The round trip.</param>
    /// <returns>The delay of the queue.</returns>
    public TimeSpan Add(TimeSpan roundTrip)
    {
        var now = _timeProvider.GetTimestamp();
        if (_base.Last is { } last && _timeProvider.GetElapsedTime(last.Value.Start, now) < BasePeriod)
        {
            last.Value = (last.Value.Start, roundTrip < last.Value.Smallest ? roundTrip : last.Value.Smallest);
        }
        else
        {
            _base.AddLast((now, roundTrip));
            if (_base.Count > BASE_PERIODS)
            {
                _base.RemoveFirst();
            }
        }

        _current.Enqueue(roundTrip);
        if (_current.Count > _currentSamples)
        {
            _current.Dequeue();
        }

        var baseline = _base.Min(p => p.Smallest);
        var current = _current.Min();

        return current - baseline;
    }
}
