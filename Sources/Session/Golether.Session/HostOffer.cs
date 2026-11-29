using Golether.Core.Networking;

namespace Golether.Session;

/// <summary>
/// What this device offers to the host of a session it joins: to lead the session after it, and how the others would
/// reach it then.
/// </summary>
/// <param name="MaxParticipants">How many people (this device included) a session of this device holds.</param>
/// <param name="Port">The port its session would listen on.</param>
/// <param name="Endpoints">The addresses of that port.</param>
/// <param name="Room">The room it would hold on the rendezvous server of the session.</param>
public sealed record HostOffer(int MaxParticipants, int Port, IReadOnlyList<PeerEndpoint> Endpoints, string Room);
