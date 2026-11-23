using Microsoft.Extensions.Time.Testing;
using Golether.Transports.Relay;

namespace Golether.Transports.Tests;

/// <summary>
/// Tests of the queue in front of a relay connection: late datagrams are dropped, requests and responses never.
/// </summary>
public sealed class RelaySendQueueTests
{
    /// <summary>
    /// While the route is held back, the datagrams that waited longer than the limit are dropped, the request between
    /// them and the fresh datagram after them are sent, in their order.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Queue_DropsLateDatagramsButNotRequests()
    {
        var token = TestContext.Current.CancellationToken;
        var time = new FakeTimeProvider();
        using var route = new StallingStream();
        var queue = new RelaySendQueue(route, time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var sending = queue.RunAsync(stop.Token);
        route.Stall();

        queue.Enqueue([1], expendable: true);
        await route.Blocked.WaitAsync(TimeSpan.FromSeconds(5), token);
        queue.Enqueue([2], expendable: true);
        queue.Enqueue([3], expendable: false);
        time.Advance(RelaySendQueue.MaxWait + TimeSpan.FromMilliseconds(1));
        queue.Enqueue([4], expendable: true);
        route.Release();

        var sent = new byte[3];
        await route.Written.ReadExactlyAsync(sent, token);
        Assert.Equal([1, 3, 4], sent);
        Assert.Equal(1, queue.Dropped);
        await stop.CancelAsync();
        await sending;
    }

    /// <summary>
    /// A route that takes nothing does not make the queue grow without a limit: the datagrams beyond it are dropped,
    /// and a request beyond it ends the connection.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Queue_LimitsWhatWaits()
    {
        var token = TestContext.Current.CancellationToken;
        using var route = new StallingStream();
        var queue = new RelaySendQueue(route, new FakeTimeProvider());
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var sending = queue.RunAsync(stop.Token);
        route.Stall();
        const int FRAME = 4096;

        // The first frame is taken off the queue and held by the route: from then on nothing leaves the queue.
        queue.Enqueue(new byte[FRAME], expendable: true);
        await route.Blocked.WaitAsync(TimeSpan.FromSeconds(5), token);
        for (var i = 0; i <= RelaySendQueue.MAX_QUEUED_BYTES / FRAME; i++)
        {
            queue.Enqueue(new byte[FRAME], expendable: true);
        }

        Assert.Equal(1, queue.Dropped);
        Assert.Throws<IOException>(() => queue.Enqueue(new byte[FRAME], expendable: false));
        await stop.CancelAsync();
        await sending;
    }

    /// <summary>
    /// Once sending stopped, a datagram is dropped and a request fails: nothing would ever send them.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Queue_RefusesFramesAfterItStopped()
    {
        var token = TestContext.Current.CancellationToken;
        using var route = new StallingStream();
        var queue = new RelaySendQueue(route, new FakeTimeProvider());
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var sending = queue.RunAsync(stop.Token);

        await stop.CancelAsync();
        await sending;
        queue.Enqueue([1], expendable: true);

        Assert.Equal(1, queue.Dropped);
        Assert.Throws<IOException>(() => queue.Enqueue([2], expendable: false));
    }
}
