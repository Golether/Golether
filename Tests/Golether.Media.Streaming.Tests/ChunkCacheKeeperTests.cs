using Golether.Core.Media;
using Golether.Media.Streaming.Caching;

namespace Golether.Media.Streaming.Tests;

/// <summary>
/// Tests of the keeper of the downloaded pieces across broken connections.
/// </summary>
public sealed class ChunkCacheKeeperTests
{
    /// <summary>
    /// The capacity of the caches in the tests.
    /// </summary>
    private const long CAPACITY = 1024 * 1024;

    /// <summary>
    /// The film of the tests.
    /// </summary>
    private static readonly MediaDescriptor _film = new() { FileName = "film.mkv", Length = 10 * 1024, ChunkSize = 1024, QuickId = new string('a', 64) };

    /// <summary>
    /// A session that comes back to the same film finds the pieces the broken one downloaded.
    /// </summary>
    [Fact]
    public void SameFilm_KeepsThePieces()
    {
        var keeper = new ChunkCacheKeeper();
        keeper.Take(_film, CAPACITY).Add(3, new byte[1024]);

        var cache = keeper.Take(_film with { FileName = "renamed.mkv" }, CAPACITY);

        Assert.True(cache.Contains(3));
    }

    /// <summary>
    /// Another film, the same file cut into other pieces, or a device that left gets a cache of its own.
    /// </summary>
    [Fact]
    public void OtherFilmOrLeaving_StartsAnew()
    {
        var keeper = new ChunkCacheKeeper();
        var first = keeper.Take(_film, CAPACITY);
        first.Add(3, new byte[1024]);

        Assert.NotSame(first, keeper.Take(_film with { QuickId = new string('b', 64) }, CAPACITY));
        Assert.NotSame(keeper.Take(_film, CAPACITY), keeper.Take(_film with { ChunkSize = 2048 }, CAPACITY));

        var kept = keeper.Take(_film, CAPACITY);
        keeper.Clear();
        Assert.NotSame(kept, keeper.Take(_film, CAPACITY));
    }
}
