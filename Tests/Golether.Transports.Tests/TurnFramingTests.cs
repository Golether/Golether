using System.Net;
using System.Security.Cryptography;
using Golether.Transports.Relay;

namespace Golether.Transports.Tests;

/// <summary>
/// Tests of the framing of TURN over TCP: where a frame ends and which frames may be lost.
/// </summary>
public sealed class TurnFramingTests
{
    /// <summary>
    /// ChannelData and indications carry datagrams and may be dropped; requests and responses may not.
    /// </summary>
    [Fact]
    public void Expendable_AreTheDatagramsOnly()
    {
        var peer = new IPEndPoint(IPAddress.Loopback, 5000);

        Assert.True(TurnFraming.IsExpendable([0x40, 0x01, 0, 3]));
        Assert.True(TurnFraming.IsExpendable(Message(Stun.SEND, Stun.CLASS_INDICATION).AddXorAddress(Stun.ATTR_XOR_PEER_ADDRESS, peer).Encode()));
        Assert.True(TurnFraming.IsExpendable(Message(Stun.DATA, Stun.CLASS_INDICATION).Encode()));
        Assert.False(TurnFraming.IsExpendable(Message(Stun.ALLOCATE, Stun.CLASS_REQUEST).Encode()));
        Assert.False(TurnFraming.IsExpendable(Message(Stun.REFRESH, Stun.CLASS_SUCCESS).Encode()));
        Assert.False(TurnFraming.IsExpendable(Message(Stun.CHANNEL_BIND, Stun.CLASS_ERROR).Encode()));
    }

    /// <summary>
    /// Frames are read whole, ChannelData with its padding; anything that is not TURN is refused.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Frames_AreReadWhole()
    {
        var token = TestContext.Current.CancellationToken;
        var request = Message(Stun.BINDING, Stun.CLASS_REQUEST).Encode();
        byte[] channelData = [0x40, 0x01, 0, 5, 1, 2, 3, 4, 5, 0, 0, 0];
        using var stream = new MemoryStream([.. channelData, .. request]);

        Assert.Equal(channelData, await TurnFraming.ReadFrameAsync(stream, token));
        Assert.Equal(request, await TurnFraming.ReadFrameAsync(stream, token));
        Assert.Null(await TurnFraming.ReadFrameAsync(stream, token));
        await Assert.ThrowsAsync<InvalidDataException>(() => TurnFraming.ReadFrameAsync(new MemoryStream([0xC0, 0, 0, 0]), token));
        await Assert.ThrowsAsync<InvalidDataException>(() => TurnFraming.ReadFrameAsync(new MemoryStream([0x40, 0x01, 0xFF, 0xFF]), token));
        await Assert.ThrowsAsync<InvalidDataException>(() => TurnFraming.ReadFrameAsync(new MemoryStream([0x40, 0x01, 0, 5, 1]), token));
    }

    /// <summary>
    /// Creates an empty message of a method and class.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="messageClass">The class.</param>
    /// <returns>The message.</returns>
    private static StunMessage Message(ushort method, ushort messageClass) => new(method, messageClass, RandomNumberGenerator.GetBytes(12));
}
