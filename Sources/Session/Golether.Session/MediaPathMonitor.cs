using Golether.Core.Identity;
using Golether.Media.Conference;
using Golether.Media.Streaming.Pacing;

namespace Golether.Session;

/// <summary>
/// Tells from the measurements of the cameras and voices whether their connection with a participant suffers: so many
/// losses or such a queue that the file must make room, before the cameras go economy or the connection breaks.
/// </summary>
public sealed class MediaPathMonitor
{
    /// <summary>
    /// The queue above the usual round trip of a connection at which it counts as suffering: well before the jitter
    /// buffer of the voices (300 ms) runs out.
    /// </summary>
    public static readonly TimeSpan QueueLimit = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// The round trip at which a connection suffers whatever its usual one: the cameras go economy there.
    /// </summary>
    public static readonly TimeSpan RoundTripLimit = TimeSpan.FromSeconds(VideoQualityPolicy.BAD_ROUND_TRIP);

    /// <summary>
    /// The longest round trip taken as a measurement.
    /// </summary>
    private static readonly TimeSpan _longestRoundTrip = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The usual round trip of each connection.
    /// </summary>
    private readonly Dictionary<PeerId, QueueDelayEstimator> _paths = [];

    /// <summary>
    /// Guards <see cref="_paths"/>.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The source of time.
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaPathMonitor"/> class.
    /// </summary>
    /// <param name="timeProvider">The source of time, the system one by default.</param>
    public MediaPathMonitor(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Takes a measurement and tells whether the connection suffers.
    /// </summary>
    /// <param name="sample">The measurement; its values come from the other side and are checked.</param>
    /// <returns><see langword="true"/> when the connection suffers.</returns>
    public bool IsStrained(MediaPathSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);

        var lossy = sample.Loss is { } loss && double.IsFinite(loss) && loss >= VideoQualityPolicy.BAD_LOSS;
        if (sample.RoundTrip is not { } roundTrip || roundTrip <= TimeSpan.Zero || roundTrip > _longestRoundTrip)
        {
            return lossy;
        }

        TimeSpan queue;
        lock (_gate)
        {
            if (!_paths.TryGetValue(sample.Peer, out var path))
            {
                // A measurement is rare (every few seconds): each one counts on its own.
                path = new QueueDelayEstimator(_timeProvider, currentSamples: 1);
                _paths[sample.Peer] = path;
            }

            queue = path.Add(roundTrip);
        }

        return lossy || queue >= QueueLimit || roundTrip >= RoundTripLimit;
    }

    /// <summary>
    /// Forgets the usual round trip of a connection that broke or came up anew: the new one may take another way.
    /// </summary>
    /// <param name="peer">The participant.</param>
    public void Forget(PeerId peer)
    {
        lock (_gate)
        {
            _paths.Remove(peer);
        }
    }
}
