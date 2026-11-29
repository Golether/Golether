using Golether.Core.Networking;
using Golether.Core.Session;
using Golether.Security.Invites;

namespace Golether.Session;

/// <summary>
/// Makes the way to a new host of a session: an invitation that pins its key and leads to its addresses and to its
/// room on the rendezvous server the session already used.
/// </summary>
public static class SuccessionInvites
{
    /// <summary>
    /// How long such an invitation is good for: it is used at once, and only by a device the new host knows.
    /// </summary>
    private static readonly TimeSpan _lifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// Makes the invitation to a new host.
    /// </summary>
    /// <param name="host">The new host.</param>
    /// <param name="sessionName">The name of the session.</param>
    /// <param name="sessionRendezvous">The rendezvous server and room of the session so far, or
    /// <see langword="null"/> when it used none.</param>
    /// <param name="signal">The signalling of the session so far, or <see langword="null"/>.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The invitation; its token means nothing to the new host, which knows the device by its key.</returns>
    public static Invite For(HostCandidate host, string sessionName, RendezvousPoint? sessionRendezvous, Uri? signal, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(host);

        var rendezvous = sessionRendezvous is not null && RendezvousPoint.IsValidRoom(host.Room)
            ? new RendezvousPoint(sessionRendezvous.Server, host.Room)
            : null;
        return new Invite
        {
            HostPeerId = host.PeerId,
            HostName = host.DisplayName,
            SessionName = sessionName,
            Endpoints = host.Endpoints.Take(Invite.MAX_ENDPOINTS).ToArray(),
            Rendezvous = rendezvous,
            Signal = rendezvous is null ? null : signal,
            Token = Invite.CreateToken(),
            ExpiresAt = now + _lifetime,
        };
    }
}
