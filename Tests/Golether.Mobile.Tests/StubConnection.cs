using Golether.Mobile.Services;
using Golether.Security.Invites;
using Golether.Session;
using Golether.Sync.Protocol;

namespace Golether.Mobile.Tests;

/// <summary>
/// The place in a session as a test wants it, without a network.
/// </summary>
internal sealed class StubConnection : IParticipantConnection
{
    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public event EventHandler<AvatarUpdate>? AvatarReceived;

    /// <inheritdoc />
    public event EventHandler<IHostConnection>? Promoted;

    /// <summary>
    /// Gets or sets the state of the session.
    /// </summary>
    public SessionSnapshot? Snapshot { get; set; }

    /// <inheritdoc />
    public bool IsReconnecting { get; set; }

    /// <inheritdoc />
    public string ReconnectMessage { get; set; } = string.Empty;

    /// <inheritdoc />
    public string? EndReason { get; set; }

    /// <summary>
    /// Gets how many times the way back was asked to hurry.
    /// </summary>
    public int Retries { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the connection was closed.
    /// </summary>
    public bool IsDisposed { get; private set; }

    /// <summary>
    /// Gets the requests the user made.
    /// </summary>
    public List<PlaybackRequest> Requests { get; } = [];

    /// <summary>
    /// Gets the invitation the phone followed to the new host, or <see langword="null"/>.
    /// </summary>
    public Invite? Followed { get; private set; }

    /// <inheritdoc />
    public Task JoinAsync(Invite invite, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task FollowAsync(Invite invite, CancellationToken cancellationToken)
    {
        Followed = invite;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public SessionSnapshot? GetSnapshot() => Snapshot;

    /// <inheritdoc />
    public Task RequestAsync(PlaybackRequest request)
    {
        Requests.Add(request);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void RetryNow() => Retries++;

    /// <summary>
    /// Gets the picture of the user the connection was given last, or <see langword="null"/>.
    /// </summary>
    public byte[]? Avatar { get; private set; }

    /// <inheritdoc />
    public Task SetAvatarAsync(byte[]? image)
    {
        Avatar = image;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        IsDisposed = true;
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Tells that the session changed.
    /// </summary>
    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Tells that this device took the session over.
    /// </summary>
    /// <param name="host">The session it leads now.</param>
    public void RaisePromoted(IHostConnection host) => Promoted?.Invoke(this, host);

    /// <summary>
    /// Delivers the picture of a participant.
    /// </summary>
    /// <param name="update">The picture.</param>
    public void RaiseAvatar(AvatarUpdate update) => AvatarReceived?.Invoke(this, update);
}
