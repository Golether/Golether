using Golether.Core.Identity;
using Golether.Core.Networking;
using Golether.Core.Session;
using Golether.Media.Streaming.Gallery;
using Golether.Security.Invites;

namespace Golether.Mobile.Services;

/// <summary>
/// A session this device hosts: what it shows, who is invited and who stays.
/// </summary>
public interface IHostConnection : ISessionConnection
{
    /// <summary>
    /// Starts the session on the network of the device: finds the rendezvous server and begins to listen.
    /// </summary>
    /// <param name="sessionName">The name of the session.</param>
    /// <param name="displayName">The name of the host.</param>
    /// <param name="cancellationToken">Stops starting.</param>
    /// <returns>A task that completes when participants may knock.</returns>
    /// <exception cref="InvalidOperationException">The session could not start; the message says why.</exception>
    Task StartAsync(string sessionName, string displayName, CancellationToken cancellationToken);

    /// <summary>
    /// Opens the session this device takes over from the host of the session it is in: the same name, the rendezvous
    /// server of the session with the room this device offered, and the members the earlier host vouched for, who
    /// come in without being asked about. Nobody is let in before <see cref="LeadAsync"/>.
    /// </summary>
    /// <param name="sessionName">The name of the session.</param>
    /// <param name="displayName">The name of this device.</param>
    /// <param name="rendezvous">The rendezvous server and the room, or <see langword="null"/>.</param>
    /// <param name="signal">The signalling that lets browsers join, or <see langword="null"/>.</param>
    /// <param name="members">The members who will come.</param>
    /// <returns>The invitation with the addresses the others reach the session at.</returns>
    /// <exception cref="InvalidOperationException">The session could not be opened.</exception>
    Invite OpenForSuccession(string sessionName, string displayName, RendezvousPoint? rendezvous, Uri? signal, IReadOnlyList<ParticipantInfo> members);

    /// <summary>
    /// Starts the session opened by <see cref="OpenForSuccession"/>: it becomes the session of the screen and lets
    /// the members in.
    /// </summary>
    /// <returns>A task that completes when the session runs.</returns>
    Task LeadAsync();

    /// <summary>
    /// Shows a film to everybody.
    /// </summary>
    /// <param name="path">The path of the file (see <see cref="Media.Streaming.Files.OpenedFiles"/>).</param>
    /// <param name="cancellationToken">Stops loading.</param>
    /// <returns>A task that completes when everybody was told.</returns>
    Task ShareMediaAsync(string path, CancellationToken cancellationToken);

    /// <summary>
    /// Shows the pictures and videos of a folder to everybody.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="stripMetadata">Whether the place, the camera and the comments are left out of the pictures.</param>
    /// <param name="cancellationToken">Stops preparing.</param>
    /// <returns>A task that completes when everybody was told.</returns>
    Task ShowGalleryAsync(GalleryFolder folder, bool stripMetadata, CancellationToken cancellationToken);

    /// <summary>
    /// Creates an invitation into the session.
    /// </summary>
    /// <param name="lifetime">How long the invitation lets people in.</param>
    /// <returns>The invitation.</returns>
    /// <exception cref="InvalidOperationException">The device has no network to put into an invitation.</exception>
    Invite CreateInvite(TimeSpan lifetime);

    /// <summary>
    /// Switches devices of a participant off.
    /// </summary>
    /// <param name="peerId">The participant.</param>
    /// <param name="microphone">Whether to switch the microphone off.</param>
    /// <param name="camera">Whether to switch the camera off.</param>
    /// <returns>A task that completes when the request was sent.</returns>
    Task SwitchOffParticipantDevicesAsync(PeerId peerId, bool microphone, bool camera);

    /// <summary>
    /// Removes a participant from the session; coming back takes a new invitation.
    /// </summary>
    /// <param name="peerId">The participant.</param>
    /// <returns>A task that completes when the participant was removed.</returns>
    Task RemoveParticipantAsync(PeerId peerId);

    /// <summary>
    /// Hands the session to a participant: the participant opens its session, the others go there, and the showing
    /// stops. The caller then closes this connection, and comes to the new host with the invitation when it stays.
    /// </summary>
    /// <param name="successor">The participant that becomes the host.</param>
    /// <param name="hostStays">Whether this phone comes to the new host as a participant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invitation to the session of the new host.</returns>
    Task<Invite> HandOverAsync(PeerId successor, bool hostStays, CancellationToken cancellationToken);
}
