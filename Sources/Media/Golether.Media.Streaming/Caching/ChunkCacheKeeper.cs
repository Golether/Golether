using Golether.Core.Media;
using Golether.Media.Streaming.Protocol;

namespace Golether.Media.Streaming.Caching;

/// <summary>
/// Keeps the pieces of the film a device has downloaded beyond the life of one connection: a participant that comes
/// back after a broken connection goes on from what it had instead of downloading the film again from its start.
/// </summary>
/// <remarks>
/// A broken connection ends the participant session, and the way back makes a new one. Each session used to make a
/// cache of its own, so every break threw away up to a gigabyte of pieces, and on a slow line the film waited for
/// minutes again. The pieces in the cache were checked against their hashes when they came; a film is the same film
/// when its key, size and piece size are the same.
/// </remarks>
public sealed class ChunkCacheKeeper
{
    /// <summary>
    /// Guards the kept cache.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The kept cache and the film it belongs to, or <see langword="null"/> when nothing is kept.
    /// </summary>
    private (ulong Key, long Length, int ChunkSize, ChunkCache Cache)? _kept;

    /// <summary>
    /// Returns the cache of a film: the kept one when it belongs to the same film, otherwise a new one that is kept
    /// in its place.
    /// </summary>
    /// <param name="media">The film.</param>
    /// <param name="capacity">The capacity of a new cache in bytes.</param>
    /// <returns>The cache.</returns>
    public ChunkCache Take(MediaDescriptor media, long capacity)
    {
        ArgumentNullException.ThrowIfNull(media);

        var key = ChunkProtocol.GetMediaKey(media);
        lock (_gate)
        {
            if (_kept is { } kept && kept.Key == key && kept.Length == media.Length && kept.ChunkSize == media.ChunkSize)
            {
                return kept.Cache;
            }

            var cache = new ChunkCache(capacity);
            _kept = (key, media.Length, media.ChunkSize, cache);
            return cache;
        }
    }

    /// <summary>
    /// Forgets the kept cache: the device left the session, and the memory is given back.
    /// </summary>
    public void Clear()
    {
        lock (_gate)
        {
            _kept = null;
        }
    }
}
