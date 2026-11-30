using Golether.Security.Invites;

namespace Golether.Mobile.Services;

/// <summary>
/// The place of this device in a session it joined by an invitation.
/// </summary>
public interface IParticipantConnection : ISessionConnection
{
    /// <summary>
    /// Raised on any thread when this device took the session over and leads it now: the host asked it to, or the host
    /// was lost and this device was next in line. The session given replaces this connection, which holds nothing more.
    /// </summary>
    event EventHandler<IHostConnection>? Promoted;

    /// <summary>
    /// Connects to the host of the invitation.
    /// </summary>
    /// <param name="invite">The invitation.</param>
    /// <param name="cancellationToken">Stops joining.</param>
    /// <returns>A task that completes when the host has answered.</returns>
    Task JoinAsync(Invite invite, CancellationToken cancellationToken);

    /// <summary>
    /// Comes to the participant this phone handed its session to: the new host knows this device and lets it in
    /// without asking, and the few moments it needs to open its session are waited out.
    /// </summary>
    /// <param name="invite">The invitation to the session of the new host.</param>
    /// <param name="cancellationToken">Stops coming.</param>
    /// <returns>A task that completes when this device is in the session.</returns>
    Task FollowAsync(Invite invite, CancellationToken cancellationToken);
}
