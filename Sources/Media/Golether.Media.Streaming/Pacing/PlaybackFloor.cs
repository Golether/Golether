namespace Golether.Media.Streaming.Pacing;

/// <summary>
/// Keeps the limits that make room for the voices and cameras from starving the film itself: a participant whose
/// player is about to run dry gets the pieces as fast as the line carries them, and otherwise never slower than the
/// film plays with a margin.
/// </summary>
/// <remarks>
/// The limits judge the line by its round trips and by the health of the cameras. On a long route (another
/// continent, a mobile network) those look bad all the time, whatever the file does, and the limits used to sink to
/// their lowest rate, far below the bitrate of a film: a second of the film took several seconds to arrive. Watching
/// the film is the point of a session, so the cameras may take only what the film leaves.
/// </remarks>
public static class PlaybackFloor
{
    /// <summary>
    /// How many times faster than the film plays its pieces may always move: the buffer grows instead of only
    /// keeping level, so a short dip of the line does not stop the picture.
    /// </summary>
    public const double MARGIN = 1.5;

    /// <summary>
    /// A buffer shorter than this is about to run dry: the pieces move without any limit until it is longer.
    /// </summary>
    public static readonly TimeSpan LowBuffer = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Applies the floor to a limit of the rate.
    /// </summary>
    /// <param name="limit">The limit in bytes per second, or <see langword="null"/> for none.</param>
    /// <param name="mediaLength">The size of the film in bytes, or 0 when it is not known.</param>
    /// <param name="duration">The duration of the film, or <see langword="null"/> when it is not known.</param>
    /// <param name="cacheAhead">How much of the film the player holds ahead of its position.</param>
    /// <param name="starving">Whether the player waits for data or has not opened the film yet.</param>
    /// <returns>The limit with the floor, or <see langword="null"/> for none.</returns>
    public static long? Apply(long? limit, long mediaLength, TimeSpan? duration, TimeSpan cacheAhead, bool starving)
    {
        if (limit is not { } rate || starving || cacheAhead < LowBuffer)
        {
            return null;
        }

        if (mediaLength <= 0 || duration is not { } length || length <= TimeSpan.Zero)
        {
            return rate;
        }

        var floor = (long)Math.Min(long.MaxValue / 2, mediaLength / length.TotalSeconds * MARGIN);

        return Math.Max(rate, floor);
    }
}
