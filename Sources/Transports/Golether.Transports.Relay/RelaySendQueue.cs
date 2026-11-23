using System.Threading.Channels;

namespace Golether.Transports.Relay;

/// <summary>
/// Sends the TURN frames of one relay connection in order and drops the datagrams that waited too long.
/// </summary>
/// <remarks>
/// <para>
/// The relay runs over TCP, which loses nothing: when the route is slower than the cameras and voices, their packets
/// do not get lost but wait, and every second of waiting is a second of delay that never goes away. Video and voice
/// survive a lost packet (the voice with its error correction, the video with its next key frame) much better than a
/// late one, so a datagram that waited longer than <see cref="MaxWait"/> is dropped instead of sent.
/// </para>
/// <para>
/// The frames are taken at once, whatever the speed of the route, and wait here, where their age is known, instead
/// of in buffers of the system or of the program on the other end. Requests and responses are never dropped. The
/// queue holds at most <see cref="MAX_QUEUED_BYTES"/>: a datagram beyond that is dropped, a request or a response
/// beyond that means the other end does not read and ends the connection.
/// </para>
/// </remarks>
internal sealed class RelaySendQueue
{
    /// <summary>
    /// The most bytes waiting at once: far more than a voice and a few cameras produce in <see cref="MaxWait"/>.
    /// </summary>
    public const int MAX_QUEUED_BYTES = 1024 * 1024;

    /// <summary>
    /// The longest a datagram may wait before it is sent: longer would be heard as a delay.
    /// </summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// The stream the frames are sent to.
    /// </summary>
    private readonly Stream _target;

    /// <summary>
    /// The clock the waits are measured with.
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// The frames waiting to be sent, in order.
    /// </summary>
    private readonly Channel<Item> _items = Channel.CreateUnbounded<Item>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>
    /// The bytes waiting in <see cref="_items"/>.
    /// </summary>
    private long _queuedBytes;

    /// <summary>
    /// The datagrams dropped so far.
    /// </summary>
    private long _dropped;

    /// <summary>
    /// Set once sending stopped: nothing more will leave.
    /// </summary>
    private volatile bool _stopped;

    /// <summary>
    /// Initializes a new instance of the <see cref="RelaySendQueue"/> class.
    /// </summary>
    /// <param name="target">The stream the frames are sent to; the caller owns it.</param>
    /// <param name="timeProvider">The clock the waits are measured with.</param>
    public RelaySendQueue(Stream target, TimeProvider timeProvider)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <summary>
    /// Gets the number of datagrams dropped so far: too late or beyond the limit of the queue.
    /// </summary>
    public long Dropped => Interlocked.Read(ref _dropped);

    /// <summary>
    /// Puts a frame in line without waiting for the route.
    /// </summary>
    /// <param name="frame">The whole TURN frame; the queue keeps it.</param>
    /// <param name="expendable">Whether the frame carries a datagram that may be dropped.</param>
    /// <exception cref="IOException">A request or a response does not fit: the other end does not read.</exception>
    public void Enqueue(byte[] frame, bool expendable)
    {
        ArgumentNullException.ThrowIfNull(frame);

        if (_stopped || Interlocked.Read(ref _queuedBytes) + frame.Length > MAX_QUEUED_BYTES)
        {
            Refuse(expendable);
            return;
        }

        Interlocked.Add(ref _queuedBytes, frame.Length);
        if (!_items.Writer.TryWrite(new Item(frame, expendable, _timeProvider.GetTimestamp())))
        {
            Interlocked.Add(ref _queuedBytes, -frame.Length);
            Refuse(expendable);
        }
    }

    /// <summary>
    /// Sends the frames in line until stopped or the stream fails.
    /// </summary>
    /// <param name="cancellationToken">Stops sending.</param>
    /// <returns>A task that completes when sending stopped.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var item in _items.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                Interlocked.Add(ref _queuedBytes, -item.Frame.Length);
                if (item.Expendable && _timeProvider.GetElapsedTime(item.Queued) > MaxWait)
                {
                    Interlocked.Increment(ref _dropped);
                    continue;
                }

                await _target.WriteAsync(item.Frame, cancellationToken).ConfigureAwait(false);
                await _target.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // The connection is over; its owner notices it on the other direction.
        }
        finally
        {
            _stopped = true;
            _items.Writer.TryComplete();
        }
    }

    /// <summary>
    /// Handles a frame that cannot be put in line: a datagram is dropped, anything else ends the connection.
    /// </summary>
    /// <param name="expendable">Whether the frame carries a datagram.</param>
    /// <exception cref="IOException">The frame is not a datagram.</exception>
    private void Refuse(bool expendable)
    {
        if (!expendable)
        {
            throw new IOException("The relay connection does not take what it is sent.");
        }

        Interlocked.Increment(ref _dropped);
    }

    /// <summary>
    /// A frame in line.
    /// </summary>
    /// <param name="Frame">The whole TURN frame.</param>
    /// <param name="Expendable">Whether the frame carries a datagram that may be dropped.</param>
    /// <param name="Queued">When the frame was put in line, as a timestamp of the clock.</param>
    private readonly record struct Item(byte[] Frame, bool Expendable, long Queued);
}
