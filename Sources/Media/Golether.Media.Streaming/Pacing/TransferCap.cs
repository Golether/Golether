namespace Golether.Media.Streaming.Pacing;

/// <summary>
/// A limit the cameras and voices put on the file: halved each time their connection suffers, let out step by step
/// while it is well, and gone once it no longer holds the file back.
/// </summary>
/// <remarks>
/// The file and the cameras may take different ways (the cameras through the relay of the host, in a connection of
/// their own): the round trips the file is paced by do not see a queue the cameras wait in. So the cameras themselves
/// tell when the file must yield.
/// </remarks>
public sealed class TransferCap
{
    /// <summary>
    /// The lowest limit, in bytes per second (1 Mbit/s): the film keeps moving even on a busy line.
    /// </summary>
    public const long MIN_RATE = TransferRateController.MIN_RATE;

    /// <summary>
    /// The share the limit keeps when the connection of the cameras suffers.
    /// </summary>
    public const double DROP = 0.5;

    /// <summary>
    /// The share by which the limit grows with each sound measurement: slower than the drop, so the file does not
    /// return to the rate that hurt the cameras a moment ago.
    /// </summary>
    public const double GROWTH = 0.1;

    /// <summary>
    /// Guards the state.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The limit in bytes per second, or <see langword="null"/> when there is none.
    /// </summary>
    private long? _limit;

    /// <summary>
    /// Gets the limit in bytes per second, or <see langword="null"/> when the file is not limited by the cameras.
    /// </summary>
    public long? Limit
    {
        get
        {
            lock (_gate)
            {
                return _limit;
            }
        }
    }

    /// <summary>
    /// Takes a measurement of the connection of the cameras and voices.
    /// </summary>
    /// <param name="strained">Whether the connection suffers (losses or a queue).</param>
    /// <param name="moving">The rate the file moved at since the previous measurement, in bytes per second.</param>
    /// <param name="governing">The rate the file may move at without this limit, in bytes per second, or
    /// <see langword="null"/> when nothing else limits it.</param>
    /// <returns><see langword="true"/> when the limit changed.</returns>
    public bool Update(bool strained, long moving, long? governing)
    {
        lock (_gate)
        {
            var previous = _limit;
            if (strained)
            {
                // A file that hardly moves is not what hurts the cameras: a limit on it would only slow the next seek.
                if (_limit is not null || moving >= MIN_RATE)
                {
                    var from = Math.Min(_limit ?? long.MaxValue, Math.Max(moving, MIN_RATE));
                    _limit = Math.Max(MIN_RATE, (long)(from * DROP));
                }
            }
            else if (_limit is { } limit)
            {
                var grown = limit + Math.Max(TransferRateController.RATE_STEP, (long)(limit * GROWTH));
                var released = grown >= TransferRateController.MAX_RATE || (governing is { } rate && grown >= rate);
                _limit = released ? null : grown;
            }

            return previous != _limit;
        }
    }

    /// <summary>
    /// Applies the limit to a rate.
    /// </summary>
    /// <param name="rate">The rate without the limit, in bytes per second, or <see langword="null"/> for no limit.</param>
    /// <returns>The lower of the two.</returns>
    public long? Apply(long? rate)
    {
        var limit = Limit;

        return (rate, limit) switch
        {
            (null, _) => limit,
            (_, null) => rate,
            _ => Math.Min(rate.Value, limit.Value),
        };
    }
}
