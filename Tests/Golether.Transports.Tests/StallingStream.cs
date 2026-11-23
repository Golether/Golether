using System.Buffers;
using System.IO.Pipelines;

namespace Golether.Transports.Tests;

/// <summary>
/// A connection in memory whose writes can be held back, as a connection whose other end stopped reading or whose
/// route is congested.
/// </summary>
internal sealed class StallingStream : Stream
{
    /// <summary>
    /// What the other end sent and this end reads.
    /// </summary>
    private readonly Pipe _inbound = new();

    /// <summary>
    /// What this end wrote; never makes a writer wait by itself.
    /// </summary>
    private readonly Pipe _outbound = new(new PipeOptions(pauseWriterThreshold: 0));

    /// <summary>
    /// Guards the switching between held back and open.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// Completed while writes pass; a write waits for it otherwise.
    /// </summary>
    private TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Completed once a write is held back since the last <see cref="Stall"/>.
    /// </summary>
    private TaskCompletionSource _blocked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Whether the stream was closed: writes fail from then on, as on a closed connection.
    /// </summary>
    private volatile bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="StallingStream"/> class, with writes passing.
    /// </summary>
    public StallingStream()
    {
        _open.SetResult();
        Incoming = _inbound.Writer.AsStream();
        Written = _outbound.Reader.AsStream();
    }

    /// <summary>
    /// Gets the other end's way in: what is written to it, this stream reads.
    /// </summary>
    public Stream Incoming { get; }

    /// <summary>
    /// Gets the other end's way out: it reads what this stream wrote.
    /// </summary>
    public Stream Written { get; }

    /// <summary>
    /// Gets a task that completes once a write is held back.
    /// </summary>
    public Task Blocked
    {
        get
        {
            lock (_gate)
            {
                return _blocked.Task;
            }
        }
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => true;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>
    /// Holds back the writes from now on.
    /// </summary>
    public void Stall()
    {
        lock (_gate)
        {
            if (_open.Task.IsCompleted)
            {
                _open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }

    /// <summary>
    /// Lets the writes pass again, the held back ones first.
    /// </summary>
    public void Release()
    {
        lock (_gate)
        {
            _open.TrySetResult();
        }
    }

    /// <inheritdoc />
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Task open;
        lock (_gate)
        {
            open = _open.Task;
            if (!open.IsCompleted)
            {
                _blocked.TrySetResult();
            }
        }

        await open.WaitAsync(cancellationToken);
        ObjectDisposedException.ThrowIf(_disposed, this);
        try
        {
            await _outbound.Writer.WriteAsync(buffer, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            // Closed between the check and the write.
            throw new ObjectDisposedException(nameof(StallingStream), ex);
        }
    }

    /// <inheritdoc />
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
        => WriteAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var result = await _inbound.Reader.ReadAsync(cancellationToken);
        var count = (int)Math.Min(buffer.Length, result.Buffer.Length);
        result.Buffer.Slice(0, count).CopyTo(buffer.Span);
        _inbound.Reader.AdvanceTo(result.Buffer.GetPosition(count));
        return count;
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
        => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _disposed = true;

            // A pending read sees the end of the stream.
            _inbound.Writer.Complete();
            _outbound.Writer.Complete();
            Release();
        }

        base.Dispose(disposing);
    }
}
