using Golether.Core.Identity;
using Golether.Core.Networking;

namespace Golether.Core.Session;

/// <summary>
/// A participant that can become the host of the session: how many people it can lead and how the others reach it
/// once it does. The addresses are those of its session port; the room is the one it will hold on the rendezvous
/// server of the session.
/// </summary>
/// <param name="PeerId">The device; the others pin its key when they come to it.</param>
/// <param name="DisplayName">The name of the participant.</param>
/// <param name="MaxParticipants">How many people (itself included) a session of this device holds.</param>
/// <param name="Endpoints">The addresses of its session port.</param>
/// <param name="Room">The room it holds on the rendezvous server of the session, or <see langword="null"/>.</param>
public sealed record HostCandidate(PeerId PeerId, string DisplayName, int MaxParticipants, IReadOnlyList<PeerEndpoint> Endpoints, string? Room)
{
    /// <summary>
    /// The most addresses a candidate gives.
    /// </summary>
    public const int MAX_ENDPOINTS = 16;

    /// <summary>
    /// The most people a candidate may claim to lead; anything above is not a device of this protocol.
    /// </summary>
    public const int MAX_LIMIT = 16;

    /// <summary>
    /// Checks a candidate that came over the network.
    /// </summary>
    /// <returns>The candidate with a normalized name and only well-formed addresses and room, or
    /// <see langword="null"/> when it names no device, no sensible limit or no way to reach it.</returns>
    public HostCandidate? Sanitize()
    {
        if (PeerId.IsEmpty || MaxParticipants is < 2 or > MAX_LIMIT)
        {
            return null;
        }

        var endpoints = SanitizeEndpoints(Endpoints);
        var room = RendezvousPoint.IsValidRoom(Room) ? Room : null;
        if (endpoints.Count == 0 && room is null)
        {
            return null;
        }

        return this with { DisplayName = ParticipantInfo.NormalizeDisplayName(DisplayName), Endpoints = endpoints, Room = room };
    }

    /// <summary>
    /// Whether this candidate can lead a session of a number of people.
    /// </summary>
    /// <param name="people">The people of the session it would lead, itself included.</param>
    /// <returns><see langword="true"/> when its sessions hold that many.</returns>
    public bool CanLead(int people) => people <= MaxParticipants;

    /// <summary>
    /// Keeps the well-formed addresses of a list that came over the network, at most <see cref="MAX_ENDPOINTS"/>,
    /// without repeats.
    /// </summary>
    /// <param name="endpoints">The addresses, or <see langword="null"/>.</param>
    /// <returns>The addresses that can be connected to.</returns>
    public static IReadOnlyList<PeerEndpoint> SanitizeEndpoints(IReadOnlyList<PeerEndpoint>? endpoints)
        => (endpoints ?? [])
            .Where(e => e.Host is not null && PeerEndpoint.TryParse(e.ToString(), out var parsed) && parsed == e)
            .Distinct()
            .Take(MAX_ENDPOINTS)
            .ToArray();
}
