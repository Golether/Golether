using System.Buffers.Binary;

namespace Golether.Transports.Relay;

/// <summary>
/// The framing of TURN over TCP (RFC 5766, section 11): a stream of STUN messages and ChannelData frames, the latter
/// padded to four bytes. Tells where a frame ends and whether losing it is harmless.
/// </summary>
internal static class TurnFraming
{
    /// <summary>
    /// The length of the part of a frame that tells its kind and length.
    /// </summary>
    public const int HEADER_LENGTH = 4;

    /// <summary>
    /// The largest frame accepted, as the relay of the host accepts no larger one.
    /// </summary>
    public const int MAX_FRAME = StunMessage.MAX_SIZE;

    /// <summary>
    /// Returns the whole length of a frame from its first four bytes.
    /// </summary>
    /// <param name="header">The first <see cref="HEADER_LENGTH"/> bytes of the frame.</param>
    /// <returns>The length with the header and the padding.</returns>
    /// <exception cref="InvalidDataException">The bytes do not start a TURN frame or the frame is too large.</exception>
    public static int FrameLength(ReadOnlySpan<byte> header)
    {
        var length = IsChannelData(header)
            ? HEADER_LENGTH + ((BinaryPrimitives.ReadUInt16BigEndian(header[2..]) + 3) & ~3)
            : StunMessage.MessageSize(header);
        if (length < HEADER_LENGTH || length > MAX_FRAME)
        {
            throw new InvalidDataException("Not a TURN frame.");
        }

        return length;
    }

    /// <summary>
    /// Tells whether a frame carries a datagram (ChannelData, a Send or a Data indication): losing it is losing a
    /// datagram, which the media over it is made to survive. Requests and responses are never expendable.
    /// </summary>
    /// <param name="header">The first <see cref="HEADER_LENGTH"/> bytes of the frame.</param>
    /// <returns><see langword="true"/> when the frame may be dropped.</returns>
    public static bool IsExpendable(ReadOnlySpan<byte> header)
        => IsChannelData(header) || (BinaryPrimitives.ReadUInt16BigEndian(header) & 0x0110) == Stun.CLASS_INDICATION;

    /// <summary>
    /// Reads one whole frame.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The frame, or <see langword="null"/> when the stream ended between frames.</returns>
    /// <exception cref="InvalidDataException">The stream is not TURN or ended inside a frame.</exception>
    public static async Task<byte[]?> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[HEADER_LENGTH];
        var read = await stream.ReadAtLeastAsync(header, HEADER_LENGTH, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return null;
        }

        if (read < HEADER_LENGTH)
        {
            throw new InvalidDataException("The TURN stream ended inside a frame.");
        }

        var frame = new byte[FrameLength(header)];
        header.CopyTo(frame, 0);
        var rest = frame.AsMemory(HEADER_LENGTH);
        if (await stream.ReadAtLeastAsync(rest, rest.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false) < rest.Length)
        {
            throw new InvalidDataException("The TURN stream ended inside a frame.");
        }

        return frame;
    }

    /// <summary>
    /// Tells whether a frame is ChannelData: its first two bits are <c>01</c>.
    /// </summary>
    /// <param name="header">The first bytes of the frame.</param>
    /// <returns><see langword="true"/> for ChannelData.</returns>
    private static bool IsChannelData(ReadOnlySpan<byte> header) => (header[0] & 0xC0) == 0x40;
}
