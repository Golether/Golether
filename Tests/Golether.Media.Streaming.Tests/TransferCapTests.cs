using Microsoft.Extensions.Time.Testing;
using Golether.Media.Streaming.Pacing;

namespace Golether.Media.Streaming.Tests;

/// <summary>
/// Tests of the limit the cameras put on the file and of the measurement of the queue it relies on.
/// </summary>
public sealed class TransferCapTests
{
    /// <summary>
    /// A rate of a moving file, in bytes per second (32 Mbit/s).
    /// </summary>
    private const long MOVING = 4 * 1024 * 1024;

    /// <summary>
    /// A connection of the cameras that suffers halves what the file really moves at, not what it was allowed.
    /// </summary>
    [Fact]
    public void Strain_HalvesTheRateTheFileMoves()
    {
        var cap = new TransferCap();

        Assert.True(cap.Update(strained: true, MOVING, governing: 64L * 1024 * 1024));

        Assert.Equal(MOVING / 2, cap.Limit);
        Assert.Equal(MOVING / 2, cap.Apply(64L * 1024 * 1024));
        Assert.Equal(MOVING / 2, cap.Apply(null));
        Assert.Equal(1024, cap.Apply(1024));
    }

    /// <summary>
    /// Every further suffering measurement halves the limit again, down to the floor that keeps the film moving.
    /// </summary>
    [Fact]
    public void Strain_KeepsHalvingDownToTheFloor()
    {
        var cap = new TransferCap();

        for (var i = 0; i < 20; i++)
        {
            cap.Update(strained: true, MOVING, governing: null);
        }

        Assert.Equal(TransferCap.MIN_RATE, cap.Limit);
    }

    /// <summary>
    /// A file that hardly moves is not what hurts the cameras: no limit is put on it, so the next seek is not slow.
    /// </summary>
    [Fact]
    public void Strain_OfAnIdleFile_PutsNoLimit()
    {
        var cap = new TransferCap();

        Assert.False(cap.Update(strained: true, moving: 0, governing: MOVING));

        Assert.Null(cap.Limit);
        Assert.Equal(MOVING, cap.Apply(MOVING));
    }

    /// <summary>
    /// While the connection is well the limit grows a little with each measurement and goes away once it no longer
    /// holds the file back.
    /// </summary>
    [Fact]
    public void Relief_GrowsTheLimitUntilItIsGone()
    {
        var cap = new TransferCap();
        cap.Update(strained: true, MOVING, governing: MOVING);
        var previous = cap.Limit!.Value;

        cap.Update(strained: false, moving: previous, governing: MOVING);
        Assert.True(cap.Limit > previous, "The limit grows.");
        Assert.True(cap.Limit < previous * 1.5, "The limit grows slowly.");

        for (var i = 0; i < 50 && cap.Limit is not null; i++)
        {
            cap.Update(strained: false, moving: cap.Limit.Value, governing: MOVING);
        }

        Assert.Null(cap.Limit);
    }

    /// <summary>
    /// Without a limit a sound measurement changes nothing.
    /// </summary>
    [Fact]
    public void Relief_WithoutALimit_ChangesNothing()
    {
        var cap = new TransferCap();

        Assert.False(cap.Update(strained: false, MOVING, governing: null));
        Assert.Null(cap.Limit);
    }

    /// <summary>
    /// An estimator that takes each round trip on its own answers to a single late one at once.
    /// </summary>
    [Fact]
    public void Estimator_OfSingleSamples_AnswersAtOnce()
    {
        var time = new FakeTimeProvider();
        var single = new QueueDelayEstimator(time, currentSamples: 1);
        var smoothed = new QueueDelayEstimator(time);
        var line = TimeSpan.FromMilliseconds(220);
        var late = TimeSpan.FromMilliseconds(900);

        single.Add(line);
        smoothed.Add(line);

        Assert.Equal(late - line, single.Add(late));
        Assert.Equal(TimeSpan.Zero, smoothed.Add(late));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QueueDelayEstimator(time, currentSamples: 0));
    }
}
